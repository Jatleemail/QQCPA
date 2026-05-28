using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.ServiceModel.DomainServices.Client;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Navigation;
using SageLightApplication.Assets.Resources;
using SageLightApplication.Controls;
using SageLightApplication.Helpers;
using SageLightApplication.Lib.Definitions;
using SageLightApplication.Lib.Helper;
using SageLightApplication.Models;
using SageLightApplication.Web.Models;
using SageLightApplication.Web.Services;
using System.Windows.Data;
using SageLightApplication.Windows;
using System.Windows.Input;
using SageLightApplication.Lib.PopupMenu;
using System.Windows.Browser;
using SageLightApplication.Controls.Data;

namespace SageLightApplication.Views.CustomerManagement
{
    public partial class ContractListPage : Page,INotifyPropertyChanged
    {
        private SearchFilter sf = new SearchFilter();
        private string _moduleID = string.Empty;
        private string _modulePath = string.Empty;
        private bool _allowOpen = false;
        private int PevPageIndex = 0;
        public int PageSize
        {
            get
            {
                return int.Parse(PageStrings.SageLightPager_Size);
            }
        }
        private CustomerDomainContext _custContext = new CustomerDomainContext();
        //分页
        private ObservableCollection<Cust_ContractBaseInfoWithOther> _listInfoView = new ObservableCollection<Cust_ContractBaseInfoWithOther>();
        public ObservableCollection<Cust_ContractBaseInfoWithOther> ListInfoView
        {
            get{
                return _listInfoView;
            }
            set 
            {
                _listInfoView = value;
            }
        }
        private PagedCollectionView _pagerSource;

        public PagedCollectionView PagerSource
        {
            get { return _pagerSource; }
            set { _pagerSource = value; }
        }
        private CustomerDomainContext _cdc = new CustomerDomainContext();
        ProcedureDomainContext _proceduredc = new ProcedureDomainContext();
        //搜索条件集合
        List<SearchConditions> _scs = new List<SearchConditions>();
        //存放现在的搜索条件
        List<SearchConditions> _nameSearchConditions = new List<SearchConditions>();
        List<SearchConditions> _searchConditions = new List<SearchConditions>();
        List<SearchConditions> _customerSearchConditions = new List<SearchConditions>();
        List<SearchConditions> _serviceSearchConditions = new List<SearchConditions>();
        List<SearchConditions> _channelSearchConditions = new List<SearchConditions>();
        List<SearchConditions> _institutionSearchConditions = new List<SearchConditions>();
        private bool isbusy;
        public bool IsBusy
        {
            get
            {
                return isbusy;
            }
            set
            {
                isbusy = value;
                OnPropertyChanged("IsBusy");
            }
        }
        public bool IsContractAdmin
        {
            get
            {
                Sys_User user = CommonDataModel.Instance.ContractAdmin.FirstOrDefault(it => it.UserID == WebContext.Current.User.UserID);
                if (user != null)
                {
                    return true;
                }
                return false;
            }
        }
        private bool _isAllSelectData = false;
        public bool IsAllSelectData
        {
            get
            {
                if (WebContext.Current.User.isSupperUser)
                {
                    _isAllSelectData = true;
                }
                else if (IsContractAdmin)
                {
                    _isAllSelectData = true;
                }
                else
                {
                    _isAllSelectData = false;
                }
                return _isAllSelectData;
            }
        }
        #region 初始化页面
        public ContractListPage()
        {
            InitializeComponent();
            this.ListDataPager.PageSize = this.PageSize;
            myToolbar.ToolbarAction += new Controls.Toolbar.ToolbarClick(myToolbar_ToolbarAction);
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
            SetToobarInCustInf();
            SetPageData();
            this.myToolbar.BBSButton.Visibility = Visibility.Collapsed;
            if (IsContractAdmin)
            {
                ListDataGrid.Columns[1].Visibility = System.Windows.Visibility.Visible;
            }
            else
            {
                ListDataGrid.Columns[1].Visibility = System.Windows.Visibility.Collapsed;
            }
        }

        #endregion

        #region 设置页面内容

        /// <summary>
        /// 设置页面级数据
        /// </summary>
        private void SetPageData()
        {
            SGComboBoxBinding binding = new SGComboBoxBinding(ChannelComboBox, WindowSourceType.channel,true);
            binding.SetChannelComboBoxData();
            //SetChannelComboBoxContext();
            binding = new SGComboBoxBinding(CustomerBox, WindowSourceType.customer, true);
            binding.SetCustomerComboBoxData();
            //SetCustomerComboBoxContext();
            InstitutionComboBox.ItemsSource = CommonDataModel.Instance.InstitutionForSearch;
            InstitutionComboBox.SelectedIndex = 0;
            //刷新业务人员
            CommonDataModel.Instance.InitSaleUser();
            myBusyIndicator.IsBusy = true;
            //添加分类
            AddSearchConditions();
            HandleConditions(false);
            //var query = _cdc.MainGetContractByUserID(WebContext.Current.User.UserID,GetUserPermission.IsSupperUser());
            //query.Completed += new EventHandler(Query_Completed);
        }

        

        private void DataPagerBindView(List<string> filter)
        {
            //查询该条件下所有数据量
            this._cdc.GetPagerItemsCountByFilter(IsAllSelectData, WebContext.Current.User.UserID, filter, "Contract_BaseInfo as a", "a.ContractID", c =>
            {
                if (c.IsComplete)
                {
                    List<int> _pageTotalList = new List<int>();
                    for (int i = 0; i < c.Value; i++)
                    {
                        _pageTotalList.Add(i);
                    }
                    _pagerSource = new PagedCollectionView(_pageTotalList);
                    ListDataPager.Source = _pagerSource;
                    DataAccountText.Text = string.Format(OtherStrings.ListAccountString, _pageTotalList.Count);
                }
            }, null);
        }
        private void LoadData(int pageSize, int pageCurrent, List<string> filter)
        {
            //查询绑定的数据
            if (pageCurrent == -1)
            {
                pageCurrent = 0;
            }
            var query = this._cdc.MainGetContractByUserID(WebContext.Current.User.UserID, IsAllSelectData, pageSize, pageCurrent + 1, true, filter);
            query.Completed += new EventHandler(Query_Completed);
        }
        /// <summary>
        /// 对合同信息进行处理
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Query_Completed(object sender, EventArgs e)
        {
            ChannelComboBox.SelectionChanged -= ChannelComboBox_SelectionChanged;
            CustomerBox.SelectionChanged -= CustomerComboBox_SelectionChanged;
            InstitutionComboBox.SelectionChanged -= InstitutionComboBox_SelectionChanged;
            try
            {
                myBusyIndicator.IsBusy = false;
                InvokeOperation<List<spGetContract_BaseInfoByCondition_Result>> result = (InvokeOperation<List<spGetContract_BaseInfoByCondition_Result>>)sender;
                if (result.HasError)
                {
                    ErrorWindow.CreateNew(result.Error.InnerException);
                }
                else if (result.IsComplete)
                {
                    List<spGetContract_BaseInfoByCondition_Result> tempcos = result.Value;
                    ListInfoView.Clear();
                    foreach (spGetContract_BaseInfoByCondition_Result tempco in tempcos)
                    {
                        Cust_ContractBaseInfoWithOther tempcowcp = new Cust_ContractBaseInfoWithOther();
                        tempcowcp.CustContractBaseInfo = tempco;
                        ListInfoView.Add(tempcowcp);
                    }
                    ListDataGrid.ItemsSource = ListInfoView;
                    PevPageIndex = 1;//标示触发页码改变事件执行条件
                    ChannelComboBox.SelectionChanged += ChannelComboBox_SelectionChanged;
                    CustomerBox.SelectionChanged += CustomerComboBox_SelectionChanged;
                    InstitutionComboBox.SelectionChanged += InstitutionComboBox_SelectionChanged;
                    ListDataGrid.UpdateLayout();
                    //读取联系人信息
                    GetConnectionPerson();
                }
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.InnerException);
            }
        }

        private void GetConnectionPerson()
        {
           
        }

        /// <summary>
        /// 对联系人信息进行处理
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void ConnectionPersonQuery_Completed(object sender, EventArgs e)
        {
            try
            {
                LoadOperation<Cust_ConnectionPerson> result = (LoadOperation<Cust_ConnectionPerson>)sender;
                if (result.IsComplete)
                {
                    if (result.TotalEntityCount >= 1)
                    {
                        List<Cust_ConnectionPerson> tempcps= result.Entities.ToList();
                        PutCPToCustList(tempcps);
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

        private void PutCPToCustList(IEnumerable<Cust_ConnectionPerson> allCP)
        {
            foreach (Cust_ContractBaseInfoWithOther temp in ListInfoView)
            {
                //List<Cust_ConnectionPerson> tempcps = allCP.Where(c => c.CustID == temp.CustOrganization.CustID).ToList();

                //temp.ConnectionPerson = tempcps;
            }
        }


        #endregion

        #region 页面事件响应

        #region 工具栏处理
        private void myToolbar_ToolbarAction(object sender, ToolbarEventArgs e)
        {
            if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Create)
            {
                //string strUri = string.Format("/Views/CustomerManagement/ContractPage.xaml" + "?ID={0}&Name={1}&Path={2}&Open={3}&ContractID={4}", 
                //_moduleID, Title, _modulePath, _allowOpen, -1);
                //this.NavigationService.Navigate(new Uri((strUri), UriKind.Relative));
                ContractWindow cw = new ContractWindow(_moduleID, Title.ToString(), _modulePath, _allowOpen, -1,0,0,string.Empty);
                cw.Unloaded += custWin_Unloaded;
                cw.IsEditor = true;
                cw.Show();
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Modify)
            {

            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Delete)
            {
                if (ListDataGrid.SelectedItem != null)
                {
                    DeleteBaseInfoData();
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Refresh)
            {
                myToolbar_ToolbarAction(sender, new ToolbarEventArgs(Constants.ToolbarAction.Cancel, string.Empty));
                SetPageData();
                SetButtonStatus();
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Export)
            {
                _cdc.ExportContractExcelFile(WebContext.Current.User.UserID, this.IsAllSelectData, 0, false, GetFilters(),
                    s =>
                    {
                        if (!s.HasError)
                        {
                            HtmlPage.Window.Eval("window.location.href='" + s.Value + "'");
                        }
                    }, null);
            }
        }

        void custWin_Unloaded(object sender, RoutedEventArgs e)
        {
            //SetPageData();
        }
        /// <summary>
        /// 删除信息
        /// </summary>
        /// <param name="currentFB"></param>
        private void DeleteBaseInfoData()
        {
            MessageBoxResult result = MessageBox.Show(string.Format(PageStrings.ContractPage_DeleteingItem, (ListDataGrid.SelectedItem as Cust_ContractBaseInfoWithOther).CustContractBaseInfo.Name), OtherStrings.MessageBox_Title, MessageBoxButton.OKCancel);
            if (result == MessageBoxResult.OK)
            {
                spGetContract_BaseInfoByCondition_Result cc = (ListDataGrid.SelectedItem as Cust_ContractBaseInfoWithOther).CustContractBaseInfo;
                if (!cc.Status.Equals(DataConfigModel.Instance.ContractStatus["Latent"]))
                {
                    MessageBox.Show(PageStrings.ContractPage_BaseInfoNotLatent, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                }
                else
                {
                    myBusyIndicator.IsBusy = true;
                    string[] tempstrs = new string[1];
                    tempstrs[0] = cc.ContractID.ToString();

                    _cdc.HasSameConditionsItem("Contract", tempstrs, null, c =>
                    {
                        if (c.Value == 1)
                        {
                            myBusyIndicator.IsBusy = false;
                            MessageBox.Show(PageStrings.ContractListPage_Reduplicate, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                        }
                        else
                        {
                           if (cc != null)
                            {
                                _proceduredc.DeleteProcedure("Contract_BaseInfo", cc.ContractID," and ContractID=" + cc.ContractID, lo =>
                                {
                                    if (lo.IsComplete)
                                    {
                                        if (lo.Value)
                                        {
                                            myBusyIndicator.IsBusy = false;
                                            MessageBox.Show(string.Format(PageStrings.ContractPage_DeleteSuccess, cc.Name));
                                            ListInfoView.Remove(ListDataGrid.SelectedItem as Cust_ContractBaseInfoWithOther);
                                        }
                                        else
                                        {
                                            MessageBox.Show(PageStrings.ContractListPage_Reduplicate);
                                        }
                                    }
                                }, null);
                            }
                        }
                    }, null);

                }
            }
        }
        /// <summary>
        /// 删除返回操作
        /// </summary>
        /// <param name="submitOperation"></param>
        private void BaseInfoDeleteCallback(SubmitOperation submitOperation)
        {
            if (submitOperation != null)
            {
                if (submitOperation.IsComplete)
                {
                    myBusyIndicator.IsBusy = false;
                    if (submitOperation.HasError)
                    {
                        ErrorWindow.CreateNew(submitOperation.Error.Message);
                    }
                    else
                    {
                        MessageBox.Show(PageStrings.CustomerPage_DeleteSuccess, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                        SetPageData();
                    }
                }
                else if (submitOperation.HasError)
                {
                    ErrorWindow.CreateNew(submitOperation.Error.Message);
                }
            }
        }

        #region 初始化工具栏按钮
        private void SetToobarInCustInf()
        {
            myToolbar.CreateButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.ModifyButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.DeleteButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.SaveButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.CancelButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.RefreshButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.SaveButton.Visibility = System.Windows.Visibility.Collapsed;
            bool[] _userPermissions = GetUserPermission.GetModulePermission(_moduleID);
            if (_userPermissions.Length > 0)
            {
                if (!_userPermissions[1])
                {
                    //无新增权限
                    myToolbar.CreateButton.Visibility = System.Windows.Visibility.Collapsed;
                    myToolbar.SaveButton.Visibility = System.Windows.Visibility.Collapsed;
                }
                //if (!_userPermissions[2])
                {
                    //无修改权限
                    myToolbar.ModifyButton.Visibility = System.Windows.Visibility.Collapsed;
                    myToolbar.SaveButton.Visibility = System.Windows.Visibility.Collapsed;
                }
                if (!_userPermissions[3])
                {
                    //无删除权限
                    myToolbar.DeleteButton.Visibility = System.Windows.Visibility.Collapsed;
                }
            }
                //隐藏操作按钮
            myToolbar.PrintButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.ExportButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.BackButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.GotoButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.StartButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.ExportButton.Visibility = Visibility.Visible;
            //初始化操作按钮状态
            SetButtonStatus();
        }

        /// <summary>
        /// 初始化操作按钮状态
        /// </summary>
        private void SetButtonStatus()
        {
            myToolbar.CreateButton.IsEnabled = true;
            myToolbar.ModifyButton.IsEnabled = true;
            myToolbar.SaveButton.IsEnabled = false;
            myToolbar.CancelButton.IsEnabled = false;
            myToolbar.DeleteButton.IsEnabled = true;
            if (this._cdc.HasChanges) myToolbar.CancelButton.IsEnabled = true;
            //myBusyIndicator.IsBusy = false;
        }
        #endregion
        #endregion
        private SystemDomainContext _sdc = new SystemDomainContext();
        private void ContractHyperLink_Click(object sender, RoutedEventArgs e)
        {
            Cust_ContractBaseInfoWithOther selectItem = ListDataGrid.SelectedItem as Cust_ContractBaseInfoWithOther;
            if (selectItem != null)
            {
                ModifyItem();
                //ContractWindow cw = new ContractWindow(_moduleID, Title.ToString(), _modulePath, _allowOpen, selectItem.CustContractBaseInfo.ContractID, 0, 0, string.Empty);
                //cw.Unloaded += custWin_Unloaded;
                //cw.Show();
            }
            
        }
        public void ModifyItem()
        {
            var query = _sdc.Load(_sdc.GetSystemMenuQuery(WebContext.Current.User.UserRoles));
            query.Completed += query_Completed;
        }
        private void query_Completed(object sender, EventArgs e)
        {
            try
            {
                Cust_ContractBaseInfoWithOther selectItem = ListDataGrid.SelectedItem as Cust_ContractBaseInfoWithOther;
                if (selectItem != null && selectItem.CustContractBaseInfo != null)
                {
                    ContractWindow cw = new ContractWindow(_moduleID, Title.ToString(), _modulePath, _allowOpen, selectItem.CustContractBaseInfo.ContractID,0,0,string.Empty);
                    LoadOperation<Sys_Module> result = (LoadOperation<Sys_Module>)sender;
                    if (result.TotalEntityCount >= 1)
                    {
                        List<Sys_Module> _allSystemModule = new List<Sys_Module>(result.Entities);
                        if (selectItem.CustContractBaseInfo.IsEditor == 1)
                        {
                            cw.IsEditor = true;
                        }
                        else
                        {
                            cw.IsEditor = false;
                        }
                    }
                    cw.Show();
                }
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.Message);
            }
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
            if (PevPageIndex > 0)
            {
                PevPageIndex = 0;
                HandleConditions(false);
            }
        }

        private void ChannelComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            SGComboBox tempcb = (SGComboBox)sender;
            if (tempcb != null)
            {
                SearchConditions tempscs;
                SearchCondition tempsc;
                _channelSearchConditions = new List<SearchConditions>();
                if (tempcb.SelectedValue != null)
                {
                    if (!tempcb.SelectedValue.Equals((int)-1) && (int)tempcb.SelectedValue != 0)
                    {
                        //筛选部门
                        tempscs = new SearchConditions();
                        tempscs.Title = "Channel";
                        tempscs.Name = "Channel";
                        //添加条件
                        tempsc = new SearchCondition();
                        tempsc.Value = tempcb.SelectedValue;
                        tempscs.Conditions.Add(tempsc);

                        _channelSearchConditions.Add(tempscs);
                    }
                }
            }
            //if (PevPageIndex > 0)
            //{
            //    PevPageIndex = 0;
            //    HandleConditions(false);
            //}
        }

        private void CustomerComboBox_SelectionChanged(object sender, EventArgs e)
        {
            SGComboBox tempcbt = (SGComboBox)sender;
            if (tempcbt != null)
            {
                SearchConditions tempscs;
                SearchCondition tempsc;
                _customerSearchConditions = new List<SearchConditions>();
                if (tempcbt.SelectedValue != null)
                {
                    if ((int)tempcbt.SelectedValue != -1 && (int)tempcbt.SelectedValue != 0)
                    {
                        //筛选客户
                        tempscs = new SearchConditions();
                        tempscs.Title = "Customer";
                        tempscs.Name = "Customer";
                        //添加条件
                        tempsc = new SearchCondition();
                        tempsc.Value = tempcbt.SelectedValue;
                        tempscs.Conditions.Add(tempsc);

                        _customerSearchConditions.Add(tempscs);
                    }
                }
            }
            //if (PevPageIndex > 0)
            //{
            //    PevPageIndex = 0;
            //    HandleConditions(false);
            //}
        }

        void InstitutionComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            ComboBox tempcbt = (ComboBox)sender;
            if (tempcbt != null)
            {
                SearchConditions tempscs;
                SearchCondition tempsc;
                _institutionSearchConditions = new List<SearchConditions>();
                if (tempcbt.SelectedValue != null)
                {
                    if (tempcbt.SelectedValue.ToString() != "-1" && tempcbt.SelectedValue.ToString() != "0")
                    {
                        //筛选机构
                        tempscs = new SearchConditions();
                        tempscs.Title = "Institution";
                        tempscs.Name = "Institution";
                        //添加条件
                        tempsc = new SearchCondition();
                        tempsc.Value = tempcbt.SelectedValue;
                        tempscs.Conditions.Add(tempsc);

                        _institutionSearchConditions.Add(tempscs);
                    }
                }
            }
        }
        public string FilterCombination(string colName, List<SearchCondition> list)
        {
            string values = "";
            foreach (SearchCondition temp in list)
            {
                int index = list.IndexOf(temp);
                if (index >= 0 && index < list.Count - 1)
                {
                    values += temp.Value.ToString() + ",";
                }
                else
                {
                    values += temp.Value.ToString();
                }
            }
            return colName + values;
        }
        private void CustSearchBox_SelectionChanged(object sender, SearchConditionsEventArgs e)
        {
            List<SearchConditions> tempscsr = e.SearchConditions;
            if (tempscsr != null)
            {
                if (tempscsr.Count >= 1)
                {
                    //DateTime start=DateTime.Now;
                    //DateTime end = start.AddDays(1);
                    //foreach (SearchConditions temps in tempscsr)
                    //{
                    //    switch (temps.Name)
                    //    {
                    //        case "begindate":
                    //            start = DateTime.Parse(temps.Conditions.First().Value.ToString());
                    //            break;
                    //        case "enddate":
                    //            end= DateTime.Parse(temps.Conditions.First().Value.ToString());
                    //            break;
                    //    }
                    //}
                    //if (start >= end)
                    //{
                    //    MessageBox.Show(OtherStrings.ValidationBeginEndTime);
                    //    return;
                    //}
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
            if (PevPageIndex > 0)
            {
                PevPageIndex = 0;
                HandleConditions(false);
            }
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
        FinanceDomainContext _fdc = new FinanceDomainContext();
        //添加筛选分类条件
        private void AddSearchConditions()
        {
            SearchConditions tempscs=null;
            SearchCondition tempsc=null;
            ObservableCollection<Cust_ContractBaseInfoWithOther> tempCOs = ListInfoView;
            try
            {
                _scs.Clear();
                if (WebContext.Current.User.isSupperUser)
                {
                    _scs = sf.AddSalesSearchConditions("SalesUserID", _scs, tempscs, tempsc);//begindate,enddate
                }
                //_scs = sf.AddDateSearchConditions("begindate",_scs, tempscs, tempsc);
                //_scs = sf.AddDateSearchConditions("enddate", _scs, tempscs, tempsc);
                foreach (SearchConditions tscs in _scs)
                {
                    tscs.Priority = tscs.Conditions.Count;
                }
                #region 加载“年度筛选”选项
                this._fdc.GetFinanceAnnuals(c =>
                {
                    if (c.IsComplete)
                    {
                        if (c.Value.Count > 0)
                        {
                            tempscs = new SearchConditions();
                            tempscs.Title = PageStrings.FinancePage_ConditionAnnualOption;
                            tempscs.Name = "Annual";
                            tempscs.CanSelectMultipleItems = true;
                            _scs.Add(tempscs);
                            foreach (spGetTable_Annuals_Result sar in c.Value)
                            {
                                if (!string.IsNullOrEmpty(sar.Annual))
                                {
                                    tempsc = new SearchCondition();
                                    tempsc.Value = sar.Annual;
                                    if (sar.Annual.Equals(System.DateTime.Now.Year.ToString()))
                                    {
                                        tempsc.IsSelected = true;
                                    }
                                    tempscs.Conditions.Add(tempsc);
                                }
                            }
                            CustSearchBox.Conditions = _scs;
                        }
                    }
                }, null);
                #endregion
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.Message);
            }
        }
        private List<string> GetFilters()
        {
            List<string> filters = new List<string>();
            filters.Clear();
            List<SearchConditions> conditions = new List<SearchConditions>();
            //联合条件
            if (_nameSearchConditions != null)
            {
                conditions.AddRange(_nameSearchConditions);
            }
            if (_customerSearchConditions != null)
            {
                conditions.AddRange(_customerSearchConditions);
            }
            if (_serviceSearchConditions != null)
            {
                conditions.AddRange(_serviceSearchConditions);
            }
            if (_channelSearchConditions != null)
            {
                conditions.AddRange(_channelSearchConditions);
            }
            if (_institutionSearchConditions != null)
            {
                conditions.AddRange(_institutionSearchConditions);
            }
            if (_searchConditions != null)
            {
                conditions.AddRange(_searchConditions);
            }
            foreach (SearchConditions tempr in conditions)
            {
                switch (tempr.Name)
                {
                    case "Name":
                        filters.Add(sf.FilterCombination("NameFunc:", tempr.Conditions));
                        break;
                    case "Customer":
                        filters.Add(sf.FilterCombination("Customers|ServiceOrganization|or:", tempr.Conditions));
                        break;
                    case "Channel":
                        filters.Add(sf.FilterCombination("ChannelID:", tempr.Conditions));
                        break;
                    case "Institution":
                        filters.Add(sf.FilterCombination("InstitutionID:", tempr.Conditions));
                        break;
                    case "SalesUserID":
                        filters.Add(sf.FilterCombination("SalesUserID:", tempr.Conditions));
                        break;
                    case "Annual":
                        filters.Add(sf.FilterCombination("Annual:", tempr.Conditions));
                        break;
                }
            }
            //if (!WebContext.Current.User.isSupperUser)
            //{
            //    filters.Add("SalesUserID|or:" + WebContext.Current.User.UserID);
            //}
            Lib.Converters.DateConverter cv = new Lib.Converters.DateConverter();
            if (BeginDate1.SelectedDate != null && BeginDate2.SelectedDate!=null)
            {
                DateTime beginDate1 = (DateTime)BeginDate1.SelectedDate;
                DateTime beginDate2 = (DateTime)BeginDate2.SelectedDate;
                filters.Add("BeginDate|DateArea:" + cv.ConvertDBTime(beginDate1) + "," + cv.ConvertDBTime(beginDate2));
            } if (EndDate1.SelectedDate != null && EndDate2.SelectedDate != null)
            {
                DateTime endDate1 = (DateTime)EndDate1.SelectedDate;
                DateTime endDate2 = (DateTime)EndDate2.SelectedDate;
                filters.Add("EndDate|DateArea:" + cv.ConvertDBTime(endDate1) + "," + cv.ConvertDBTime(endDate2));
            }
            return filters;
        }
        //处理筛选条件
        private void HandleConditions(bool isPagerChanged)
        {
            List<string> filters = GetFilters();
            if (!isPagerChanged)
            {
                DataPagerBindView(filters);
            }
            LoadData(this.PageSize, ListDataPager.PageIndex, filters);
        }
        void ImgShare_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            Cust_ContractBaseInfoWithOther selectItem = ListDataGrid.SelectedItem as Cust_ContractBaseInfoWithOther;
            if (selectItem != null)
            {
                Windows.ShareWindow window = new Windows.ShareWindow(selectItem.CustContractBaseInfo.ContractID, Windows.ShareTable.Contract_BaseInfo);
                window.Show();
            }
        }
        void Menu_RemoveItem(object sender, MouseButtonEventArgs e)
        {
            DeleteBaseInfoData();
        }
        void Menu_ModifyItem(object sender, MouseButtonEventArgs e)
        {
            Cust_ContractBaseInfoWithOther selectItem = ListDataGrid.SelectedItem as Cust_ContractBaseInfoWithOther;
            if (selectItem != null)
            {
                ModifyItem();
                //ContractWindow cw = new ContractWindow(_moduleID, Title.ToString(), _modulePath, _allowOpen, selectItem.CustContractBaseInfo.ContractID,0,0,string.Empty);
                //cw.Unloaded += custWin_Unloaded;
                //cw.Show();
            }
        }
        #endregion

        SageLightPopupMenu popupMenu;
        private void ImgMenu_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            //点击菜单按钮时，加载按钮，弹出菜单
            popupMenu = LstPopupMenu;
            popupMenu.Items.Clear();
            if (WebContext.Current.User.isSupperUser)
            {
                MenuSettings.AddItemToMenus(popupMenu, 0, "ShareItemMenu", "共享设置", false, ImgShare_MouseLeftButtonUp, "/Assets/Resources/Icons/MenuIcon/Increase.png");
                MenuSettings.AddItemToMenus(popupMenu, 1, "ModifyItemMenu", "修    改", false, Menu_ModifyItem, "/Assets/Resources/Icons/ActionIcon/edit.png");
                MenuSettings.AddItemToMenus(popupMenu, 2, "RemoveItemMenu", "删    除", false, Menu_RemoveItem, "/Assets/Resources/Icons/ActionIcon/delete.png");
                if (popupMenu.Items.Count > 0)
                {
                    popupMenu.TriggerLeftClick(sender, sender, e);
                }
            }
            else
            {
                Cust_ContractBaseInfoWithOther selectItem = ListDataGrid.SelectedItem as Cust_ContractBaseInfoWithOther;
                if (selectItem != null && selectItem.CustContractBaseInfo != null)
                {
                    if (selectItem.CustContractBaseInfo.IsEditor == 1)
                    {
                        MenuSettings.AddItemToMenus(popupMenu, 0, "ShareItemMenu", "共享设置", false, ImgShare_MouseLeftButtonUp, "/Assets/Resources/Icons/MenuIcon/Increase.png");
                        MenuSettings.AddItemToMenus(popupMenu, 1, "ModifyItemMenu", "修    改", false, Menu_ModifyItem, "/Assets/Resources/Icons/ActionIcon/edit.png");
                        MenuSettings.AddItemToMenus(popupMenu, 2, "RemoveItemMenu", "删    除", false, Menu_RemoveItem, "/Assets/Resources/Icons/ActionIcon/delete.png");
                        if (popupMenu.Items.Count > 0)
                        {
                            popupMenu.TriggerLeftClick(sender, sender, e);
                        }
                    }
                }
            }
        }

        private void ListDataPager_PageIndexChanged(object sender, EventArgs e)
        {
            if (PevPageIndex > 0)
            {
                HandleConditions(true);
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        public void OnPropertyChanged(string propertyName)
        {
            if (PropertyChanged != null)
            {
                PropertyChanged(this, new PropertyChangedEventArgs(propertyName));
            }
        }
        /// <summary>
        /// 初始化操作按钮状态
        /// </summary>
        private void SetButtonStatus(bool isEditor)
        {
            if (isEditor)
            {
                myToolbar.CreateButton.IsEnabled = true;
                myToolbar.ModifyButton.IsEnabled = true;
                myToolbar.SaveButton.IsEnabled = false;
                myToolbar.CancelButton.IsEnabled = false;
                myToolbar.DeleteButton.IsEnabled = true;
                if (this._cdc.HasChanges) myToolbar.CancelButton.IsEnabled = true;
            }
            else
            {
                myToolbar.CreateButton.IsEnabled = true;
                myToolbar.ModifyButton.IsEnabled = false;
                myToolbar.SaveButton.IsEnabled = false;
                myToolbar.CancelButton.IsEnabled = false;
                myToolbar.DeleteButton.IsEnabled = false;
            }
            //myBusyIndicator.IsBusy = false;
        }
        private void ListDataGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (WebContext.Current.User.isSupperUser)
            {
                SetButtonStatus(true);
            }
            else
            {
                Cust_ContractBaseInfoWithOther selectItem = ListDataGrid.SelectedItem as Cust_ContractBaseInfoWithOther;
                if (selectItem != null && selectItem.CustContractBaseInfo != null)
                {
                    if (selectItem.CustContractBaseInfo.IsEditor == 1)
                    {
                        SetButtonStatus(true);
                    }
                    else
                    {
                        SetButtonStatus(false);
                    }
                }
            }
        }

        private void checkReturn_Checked(object sender, RoutedEventArgs e)
        {
            CheckBox ck = (CheckBox)sender;
            Cust_ContractBaseInfoWithOther custContract = ((CheckBox)sender).DataContext as Cust_ContractBaseInfoWithOther;
            if (custContract != null)
            {
                var query = _cdc.Load(_cdc.GetContract_BaseInfoQuery().Where(it => it.ContractID == custContract.CustContractBaseInfo.ContractID));
                query.Completed += (s, ev) =>
                {
                    IEnumerator<Contract_BaseInfo> ie = query.Entities.GetEnumerator();
                    if (ie.MoveNext())
                    {
                        if (ie.Current != null)
                        {
                            Contract_BaseInfo cb = ie.Current;
                            if (cb != null)
                            {
                                cb.IsReturn = ck.IsChecked;
                                _cdc.SubmitChanges();
                            }
                        }
                    }
                };
            }
        }
    }

    public class Cust_ContractBaseInfoWithOther : INotifyPropertyChanged
    {
        private List<Contract_Receiveable> _contractDetailInfo;
        public List<Contract_Receiveable> ContractDetailInfo
        {
            get { return _contractDetailInfo; }
            set 
            {
                _contractDetailInfo = value;
                OnPropertyChanged("ContractDetailInfo");
            }
        }

        private spGetContract_BaseInfoByCondition_Result _custContractBaseInfo;
        public spGetContract_BaseInfoByCondition_Result CustContractBaseInfo
        {
            get { return _custContractBaseInfo; }
            set { _custContractBaseInfo = value; }
        }

        public Cust_ContractBaseInfoWithOther()
        {
            
        }

        #region INotifyPropertyChanged Members
        public event PropertyChangedEventHandler PropertyChanged;

        public void OnPropertyChanged(string propertyName)
        {
            if (PropertyChanged != null)
            {
                PropertyChanged(this, new PropertyChangedEventArgs(propertyName));
            }
        }
        #endregion
    }
}
