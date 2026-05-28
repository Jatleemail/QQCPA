using System;
using System.Collections.Generic;
using System.Linq;
using System.ServiceModel.DomainServices.Client;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Navigation;
using SageLightApplication.Assets.Resources;
using SageLightApplication.Controls;
using SageLightApplication.Lib.Definitions;
using SageLightApplication.Lib.Helper;
using SageLightApplication.Models;
using SageLightApplication.Web.Models;
using SageLightApplication.Web.Services;
using System.Windows.Data;

namespace SageLightApplication.Views.PersonnelManagement
{
    public partial class PersonnelListPage : Page
    {
        private string _moduleID = string.Empty;
        private string _modulePath = string.Empty;
        private bool _allowOpen = false;

        //分页
        private PagedCollectionView _listInfoView;
        public PagedCollectionView ListInfoView
        {
            get
            {
                if (_listInfoView == null)
                {
                    this._listInfoView = new PagedCollectionView(_allUsers);
                    this._listInfoView.PageSize = 20;
                }
                return _listInfoView;
            }
        }

        private SystemDomainContext _sdc = new SystemDomainContext();
        //搜索条件集合
        List<SearchConditions> _scs = new List<SearchConditions>();
        //全部用户
        List<Sys_User> _allUsers;
        //保存临时结果用户群
        List<Sys_User> _resuleUsers = new List<Sys_User>();
        //存放现在的搜索条件
        List<SearchConditions> _nameSearchConditions = new List<SearchConditions>();
        List<SearchConditions> _departmentSearchConditions = new List<SearchConditions>();
        List<SearchConditions> _searchConditions = new List<SearchConditions>();

        #region 初始化页面
        public PersonnelListPage()
        {
            InitializeComponent();

        }

        // 当用户导航到此页面时执行。
        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            if (!WebContext.Current.User.IsAuthenticated)
            {
                //未经验证用户身份
                this.NavigationService.Navigate(new Uri("/Views/DefaultPage.xaml", UriKind.Relative));
            }
            else
            {
                //已验证用户身份
                if (this.NavigationContext.QueryString.ContainsKey("ID"))
                    this._moduleID = this.NavigationContext.QueryString["ID"];

                if (this.NavigationContext.QueryString.ContainsKey("Name"))
                    this.Title = this.NavigationContext.QueryString["Name"];

                if (this.NavigationContext.QueryString.ContainsKey("Path"))
                    this._modulePath = this.NavigationContext.QueryString["Path"];

                if (this.NavigationContext.QueryString.ContainsKey("Open"))
                    this._allowOpen = this.NavigationContext.QueryString["Open"].ToLower() == "true" ? true : false;
            }
        }

        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            SetPageData();
        }

        #endregion

        #region 设置页面内容
       
        /// <summary>
        /// 设置页面级数据
        /// </summary>
        private void SetPageData()
        {
            //设置部门COMBOBOX内容
            DepartmentComboBox.ItemsSource = CommonDataModel.Instance.Organization;

            var query = this._sdc.Load(_sdc.GetAnyStatusUserQuery((int)DataConfigModel.Instance.UserStatus["Activity"]));
            query.Completed += new EventHandler(Query_Completed);
        }

        /// <summary>
        /// 对用户信息进行处理
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Query_Completed(object sender, EventArgs e)
        {
            try
            {
                LoadOperation<Sys_User> result = (LoadOperation<Sys_User>)sender;
                if (result.IsComplete)
                {
                    if (result.TotalEntityCount >= 1)
                    {
                        _allUsers = result.Entities.ToList();
                        if (_allUsers != null)
                        {
                            _resuleUsers.Clear();
                            _resuleUsers.AddRange(_allUsers);
                        }
                        else
                        {
                            _allUsers = new List<Sys_User>();
                        }
                        ListDataPager.Source = ListInfoView;
                        UserListDataGrid.ItemsSource = ListInfoView;
                        DataAccountText.Text = string.Format(OtherStrings.ListAccountString, _allUsers.Count);
                        //添加分类
                        AddSearchConditions();
                    }
                }
                else if (result.HasError)
                {
                    ErrorWindow.CreateNew(result.Error.InnerException);
                }
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.InnerException);
            }
        }

        #endregion

        #region 页面事件响应
        private void UserInfoHyperLink_Click(object sender, RoutedEventArgs e)
        {
           int userID=(UserListDataGrid.SelectedItem as Sys_User).UserID;
           string strUri = string.Format("/Views/PersonnelManagement/PersonnelPage.xaml" + "?ID={0}&Name={1}&Path={2}&Open={3}&UserID={4}", _moduleID, Title, _modulePath, _allowOpen, (sender as HyperlinkButton).Tag.ToString());
           this.NavigationService.Navigate(new Uri((strUri), UriKind.Relative));
        }

        private void SearchToolbar_ToolbarAction(object sender, ToolbarEventArgs e)
        {
            if (e.ToolbarAction == Constants.ToolbarAction.Search)
            {
                string tempStext = (string)e.Content;
                SearchConditions tempscs;
                SearchCondition tempsc;
                _nameSearchConditions = new List<SearchConditions>();
                if (!string.IsNullOrEmpty(tempStext))
                {
                    tempscs = new SearchConditions();
                    tempscs.Title = "Name";
                    tempscs.Name = "Name";
                    //添加条件
                    tempsc = new SearchCondition();
                    tempsc.Value = tempStext;
                    tempscs.Conditions.Add(tempsc);

                    _nameSearchConditions.Add(tempscs);
                }
            }
            HandleConditions();
        }

        private void DepartmentComboBox_SelectItemEvent(object sender, EventArgs e)
        {
            ComboBoxTree tempcbt = (ComboBoxTree)sender;
            if (tempcbt != null)
            {
                SearchConditions tempscs;
                SearchCondition tempsc;
                _departmentSearchConditions = new List<SearchConditions>();
                if (tempcbt.SelectedValue != null)
                {
                    //筛选部门
                    tempscs = new SearchConditions();
                    tempscs.Title = "Department";
                    tempscs.Name = "Department";
                    //添加条件
                    tempsc = new SearchCondition();
                    tempsc.Value = (string)tempcbt.SelectedValue;
                    tempscs.Conditions.Add(tempsc);

                    _departmentSearchConditions.Add(tempscs);
                }
            }
            HandleConditions();
        }

        private void UserSearchBox_SelectionChanged(object sender, SearchConditionsEventArgs e)
        {
            List<SearchConditions> tempscsr = e.SearchConditions;
            if (_resuleUsers.Count >= 1)
            {
                if (tempscsr != null)
                {
                    if (tempscsr.Count >= 1)
                    {
                        _searchConditions = tempscsr;
                    }
                    else
                    {
                        _searchConditions = null;
                    }
                }
                else
                {
                    _searchConditions = null;
                }
            }
            HandleConditions();
        }

        #endregion

        #region 页面处理方法

        /// <summary>
        /// 判断分类是否在分类组里
        /// </summary>
        /// <param name="conditions"></param>
        /// <param name="name"></param>
        /// <returns></returns>
        private int ConditionsContains(List<SearchConditions> conditions, string name)
        {
            int result = -1;
            bool withName = false;
            foreach (SearchConditions tempscs in conditions)
            {
                result++;
                if (tempscs.Title.Equals(name, StringComparison.OrdinalIgnoreCase))
                {
                    withName = true;
                    break;
                }

            }
            if (withName == false)
            {
                result = -1;
            }
            return result;
        }

        /// <summary>
        ///判断条件是否在分类里
        /// </summary>
        /// <param name="conditions">条件集合</param>
        /// <param name="valueCaption">查找的条件值</param>
        /// <param name="toValueCaption">查找的条件第2值，若没有填""</param>
        /// <returns></returns>
        private int ConditionContains(List<SearchCondition> conditions, string valueCaption, string toValueCaption)
        {
            int result = -1;
            bool withName = false;
            foreach (SearchCondition tempscs in conditions)
            {
                result++;
                if (tempscs.ValueCaption.Equals(valueCaption, StringComparison.OrdinalIgnoreCase) &&
                    tempscs.ToValueCaption.Equals(toValueCaption, StringComparison.OrdinalIgnoreCase))
                {
                    withName = true;
                    break;
                }

            }
            if (withName == false)
            {
                result = -1;
            }
            return result;
        }

        //添加筛选分类条件
        private void AddSearchConditions()
        {

            SearchConditions tempscs;
            SearchCondition tempsc;
            List<Sys_User> tempSUs = _resuleUsers;
            try
            {
                _scs.Clear();

                #region //添加部门分类

                //tempscs = new SearchConditions();
                //tempscs.Title = "部门";
                //tempscs.Name = "Department";
                //tempscs.CanSelectMultipleItems = true;
                //_scs.Add(tempscs);
                //foreach (Sys_User tempuser in UserListDataGrid.ItemsSource)
                //{
                //    string tempStr = string.Empty;
                //    int tempint = 0;

                //    tempStr = tempuser.OrganizationID.ToString();

                //    //转换部门名称
                //    ObservableCollection<Sys_Organization> tempsos = CommonDataModel.Instance.Organization;
                //    if (tempsos != null)
                //    {
                //        Sys_Organization tempso = tempsos.SingleOrDefault(c => c.OrganizationID.Equals(tempuser.OrganizationID));
                //        if (tempso != null)
                //        {
                //            tempStr = tempso.Name;
                //        }
                //    }

                //    tempint = _scs.Count - 1;
                //    //判断条件是否存在
                //    int tempCindex = ConditionContains(_scs[tempint].Conditions, tempStr, "");
                //    if (tempCindex == -1)
                //    {
                //        //添加条件
                //        tempsc = new SearchCondition();
                //        tempsc.Value = tempuser.OrganizationID;
                //        tempsc.ValueCaption = tempStr;
                //        tempsc.Priority = 0;
                //        _scs[tempint].Conditions.Add(tempsc);
                //    }
                //    else
                //    {
                //        _scs[tempint].Conditions[tempCindex].Priority++;
                //    }
                //}
                //if (_scs[_scs.Count - 1].Conditions.Count <= 1)
                //{
                //    _scs.RemoveAt(_scs.Count - 1);
                //}

                #endregion

                #region //添加入职时间分类
                tempscs = new SearchConditions();
                tempscs.Title = PageStrings.PersonnelListPage_WordWorkTime;
                tempscs.Name = "date";
                tempscs.CanSelectMultipleItems = true;
                _scs.Add(tempscs);
                if (tempSUs.Count > 0)
                {

                    int tempint = 0;
                    DateTime minDate = new DateTime();
                    DateTime maxDate = new DateTime();
                    List<DateTime> allDate = new List<DateTime>();
                    DateTime? tempminDate = new DateTime?();
                    DateTime? tempmaxDate = new DateTime?();
                    minDate = (DateTime)tempSUs.Min(c => c.CreateTime);
                    maxDate = (DateTime)tempSUs.Max(c => c.CreateTime);
                    tempminDate = (DateTime?)tempSUs.Min(c => c.CreateTime);
                    tempmaxDate = (DateTime?)tempSUs.Max(c => c.CreateTime);

                    if (tempminDate != null && tempminDate != null)
                    {
                        minDate = (DateTime)tempminDate;
                        maxDate = (DateTime)tempmaxDate;
                        tempint = _scs.Count - 1;

                        tempsc = new SearchCondition();
                        tempsc.Value = minDate;
                        tempsc.ValueCaption = minDate.ToShortDateString();
                        tempsc.ToValue = maxDate;
                        tempsc.ToValueCaption = maxDate.ToShortDateString();
                        tempsc.AllowsModify = true;
                        tempsc.Priority = 0;
                        if (ConditionContains(_scs[tempint].Conditions, tempsc.ValueCaption, tempsc.ToValueCaption) == -1)
                        {
                            _scs[tempint].Conditions.Add(tempsc);
                        }

                        foreach (Sys_User tempsu in tempSUs)
                        {
                            if (tempsu.CreateTime != null)
                            {
                                string tempStr = ((DateTime)tempsu.CreateTime).Year.ToString();
                                DateTime tempDate = new DateTime(((DateTime)tempsu.CreateTime).Year, 1, 1);

                                tempStr = tempStr + PageStrings.FileSearchPage_WordYear;

                                int tempCindex = ConditionContains(_scs[tempint].Conditions, tempStr, "");

                                if (tempCindex == -1)
                                {
                                    tempsc = new SearchCondition();
                                    tempsc.Value = tempDate;
                                    tempsc.ValueCaption = tempStr;
                                    tempsc.Priority = 0;
                                    _scs[tempint].Conditions.Add(tempsc);
                                }
                                else
                                {
                                    _scs[tempint].Conditions[tempCindex].Priority++;
                                }
                            }
                        }
                    }
                }

                if (_scs[_scs.Count - 1].Conditions.Count == 0)
                {
                    _scs.RemoveAt(_scs.Count - 1);
                }
                #endregion

                foreach (SearchConditions tscs in _scs)
                {
                    tscs.Priority = tscs.Conditions.Count;
                }

                UserSearchBox.Conditions = _scs;
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.Message);
            }
        }

        //处理筛选条件
        private void HandleConditions()
        {
            List<SearchConditions> conditions = new List<SearchConditions>();
            //联合条件
            if (_nameSearchConditions != null)
            {
                conditions.AddRange(_nameSearchConditions);
            }
            if (_departmentSearchConditions != null)
            {
                conditions.AddRange(_departmentSearchConditions);
            }
            if (_searchConditions != null)
            {
                conditions.AddRange(_searchConditions);
            }

            List<Sys_User> result = new List<Sys_User>();
            if (conditions != null && conditions.Count > 0)
            {
                result.AddRange(_resuleUsers);

                #region//姓名筛选
                foreach (SearchConditions tempr in conditions)
                {
                    List<Sys_User> tempResult = new List<Sys_User>();
                    if (tempr.Name.Equals("Name"))
                    {
                        //筛选姓名
                        IEnumerable<Sys_User> tempfr;
                        tempfr = _resuleUsers.Where(delegate(Sys_User c)
                        {
                            bool tresult = false;
                            foreach (SearchCondition tempsc in tempr.Conditions)
                            {
                                string tempstrvalue = (string)tempsc.Value;
                                if (StringLike.Like(c.Name, tempstrvalue))
                                {
                                    tresult = true;
                                    break;
                                }
                            }
                            return tresult;
                        });

                        if (tempfr.ToList().Count >= 1)
                        {
                            tempResult = tempfr.ToList();
                        }

                        result.Clear();
                        if (tempResult.Count >= 1)
                        {
                            result.AddRange(tempResult);
                            break;
                        }
                    }
                }
                #endregion

                #region//部门筛选
                foreach (SearchConditions tempr in conditions)
                {
                    List<Sys_User> tempResult = new List<Sys_User>();
                    if (tempr.Name.Equals("Department"))
                    {

                        IEnumerable<Sys_User> tempfr;
                        tempfr = result.Where(delegate(Sys_User c)
                        {
                            bool tresult = false;
                            if (c.OrganizationID != null)
                            {
                                string[] ids = ((string)c.OrganizationID).Split(',');
                                foreach (string tempOrganizationID in ids)
                                {
                                    foreach (SearchCondition tempsc in tempr.Conditions)
                                    {
                                        string tempstrvalue = (string)tempsc.Value;
                                        string tempstr = string.Empty;
                                        if (tempOrganizationID.Length < tempstrvalue.Length)
                                        {
                                            tresult = false;
                                            break;
                                        }
                                        else
                                        {
                                            tempstr = tempOrganizationID.Substring(0, tempstrvalue.Length);
                                        }
                                        if (tempstr.Equals(tempstrvalue))
                                        {
                                            tresult = true;
                                            break;
                                        }
                                    }
                                    if (tresult)
                                    {
                                        break;
                                    }
                                }
                            }
                            return tresult;

                        }
                        );

                        if (tempfr.ToList().Count >= 1)
                        {
                            tempResult = tempfr.ToList();
                        }

                        result.Clear();
                        if (tempResult.Count >= 1)
                        {
                            result.AddRange(tempResult);
                            break;
                        }
                    }
                }
                #endregion

                #region//入职时间筛选
                foreach (SearchConditions tempr in conditions)
                {
                    List<Sys_User> tempResult = new List<Sys_User>();
                    if (tempr.Name.Equals("date"))
                    {

                        IEnumerable<Sys_User> tempfr;
                        tempfr = result.Where(delegate(Sys_User c)
                        {
                            bool tresult = false;
                            if (c.CreateTime != null)
                            {
                                DateTime tempDate = (DateTime)c.CreateTime;
                                foreach (SearchCondition tempsc in tempr.Conditions)
                                {
                                    if (tempsc.Value == null)
                                    {
                                        break;
                                    }
                                    DateTime bDate = (DateTime)tempsc.Value;
                                    DateTime eDate = DateTime.Now;
                                    if (tempsc.ToValue == null)
                                    {
                                        if (tempDate.Year == bDate.Year)
                                        {
                                            tresult = true;
                                            break;
                                        }
                                    }
                                    else
                                    {
                                        eDate = (DateTime)tempsc.ToValue;
                                        if (tempDate >= bDate && tempDate <= eDate.AddDays(1))
                                        {
                                            tresult = true;
                                            break;
                                        }
                                    }

                                }
                            }
                            return tresult;
                        }
                        );

                        if (tempfr.ToList().Count >= 1)
                        {
                            tempResult = tempfr.ToList();
                        }

                        result.Clear();
                        if (tempResult.Count >= 1)
                        {
                            result.AddRange(tempResult);
                            break;
                        }
                    }

                }
                #endregion
            }
            else
            {
                result.Clear();
                result.AddRange(_resuleUsers);
            }

            UserListDataGrid.ItemsSource = result;
        }
        #endregion       
        
    }
}
