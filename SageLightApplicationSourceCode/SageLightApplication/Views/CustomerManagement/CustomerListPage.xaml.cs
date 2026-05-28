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
using System.Windows.Input;
using SageLightApplication.Lib.PopupMenu;
using System.Windows.Browser;
using SageLightApplication.Controls.Data;
using SageLightApplication.Windows;

namespace SageLightApplication.Views.CustomerManagement
{
    public partial class CustomerListPage : Page
    {
        private SearchFilter sf = new SearchFilter();
        private string _moduleID = string.Empty;
        private string _modulePath = string.Empty;
        private bool _allowOpen = false;
        private bool _isService = false;
        private int PevPageIndex = 0;
        public int PageSize
        {
            get
            {
                return int.Parse(PageStrings.SageLightPager_Size);
            }
        }
        private CustomerDomainContext _cdc = new CustomerDomainContext();
        private SystemDomainContext _sdc = new SystemDomainContext();
        private ProcedureDomainContext _proceduredc = new ProcedureDomainContext();
        //搜索条件集合
        List<SearchConditions> _scs = new List<SearchConditions>();
        //存放现在的搜索条件
        List<SearchConditions> _nameSearchConditions = new List<SearchConditions>();
        List<SearchConditions> _searchConditions = new List<SearchConditions>();
        List<SearchConditions> _departmentSearchConditions = new List<SearchConditions>();
        List<SearchConditions> _channelSearchConditions = new List<SearchConditions>();
        List<SearchConditions> _customerCategorySearchCondtions = new List<SearchConditions>();
        List<SearchConditions> _customerServiceTypeSearchCondtions = new List<SearchConditions>();
     
        private ObservableCollection<Cust_OrganizationWithCP> _custInfoView = new ObservableCollection<Cust_OrganizationWithCP>();
        public ObservableCollection<Cust_OrganizationWithCP> CustInfoView
        {
            get
            {
                return _custInfoView;
            }
            set
            {
                _custInfoView = value;
            }
        }
        private PagedCollectionView _pagerSource;

        public PagedCollectionView PagerSource
        {
            get { return _pagerSource; }
            set { _pagerSource = value; }
        }
        #region 初始化页面
        public CustomerListPage()
        {
            InitializeComponent();
            InitializeProjectData();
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

                if (this.NavigationContext.QueryString.ContainsKey("IsService"))
                    this._isService = this.NavigationContext.QueryString["IsService"].ToLower() == "true" ? true : false;
            }
        }

        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            SetToobarInCustInf();
            this.myToolbar.BBSButton.Visibility = Visibility.Collapsed;
            ListDataPager.PageSize = PageSize;
            SetPageData();
        }

        private void InitializeProjectData()
        {
            CommonDataModel.Instance.InitRegionData();
            CommonDataModel.Instance.InitOrganizationData();
            CommonDataModel.Instance.InitSysRole();
        }

        #endregion

        #region 设置页面内容

        /// <summary>
        /// 设置页面级数据
        /// </summary>
        private void SetPageData()
        {
            SGComboBoxBinding binding = new SGComboBoxBinding(ChannelComboBox, WindowSourceType.channel, true);
            binding.SetChannelComboBoxData();
            //刷新业务人员
            CommonDataModel.Instance.InitSaleUser();

            //设置客户类别ComboBox内容
            //CustomerCategoryComboBox.SelectionChanged -= CustomerCategoryComboBox_SelectionChanged;
            //ObservableCollection<Sys_Dictionary> mytemp = new ObservableCollection<Sys_Dictionary>();
            //Sys_Dictionary tempxx = new Sys_Dictionary();
            //tempxx.DictionaryID = -1;
            //tempxx.Name = ControlStrings.SearchBox_NoRestrictions;
            //mytemp.Add(tempxx);
            //foreach (Sys_Dictionary tp in DictionaryModel.Instance.CustomerCategoryForSearch)
            //{
            //    mytemp.Add(tp);
            //}
            //CustomerCategoryComboBox.ItemsSource = mytemp;
            //CustomerCategoryComboBox.SelectedIndex = 0;
            //CustomerCategoryComboBox.SelectionChanged += CustomerCategoryComboBox_SelectionChanged;

            //设置服务类型ComboBox内容
            ServiceTypeComboBox.SelectionChanged -= ServiceTypeComboBox_SelectionChanged;
            ObservableCollection<Sys_Dictionary> serviceTemp = new ObservableCollection<Sys_Dictionary>();
            Sys_Dictionary service_tempxx = new Sys_Dictionary();
            service_tempxx.DictionaryID = -1;
            service_tempxx.Name = ControlStrings.SearchBox_NoRestrictions;
            serviceTemp.Add(service_tempxx);
            foreach (Sys_Dictionary tp in DictionaryModel.Instance.CustomerType)
            {
                serviceTemp.Add(tp);
            }
            ServiceTypeComboBox.ItemsSource = serviceTemp;
            ServiceTypeComboBox.SelectedIndex = 0;
            ServiceTypeComboBox.SelectionChanged += ServiceTypeComboBox_SelectionChanged;
            myBusyIndicator.IsBusy = true;
            //添加分类
            AddSearchConditions();
            HandleConditions(false);
        }
        private void DataPagerBindView(List<string> filter)
        {
            //查询该条件下所有数据量
            this._cdc.GetPagerItemsCountByFilter(WebContext.Current.User.isSupperUser, WebContext.Current.User.UserID, filter,"Cust_Organization","CustID", c => {
                if (c.IsComplete)
                {
                    List<int> _pageTotalList = new List<int>();
                    for (int i = 0; i < c.Value; i++)
                    {
                        _pageTotalList.Add(i);
                    }
                    _pagerSource = new PagedCollectionView(_pageTotalList);
                    ListDataPager.Source = _pagerSource;
                    //输出查询结果的记录总数
                    DataAccountText.Text = string.Format(OtherStrings.ListAccountString, _pageTotalList.Count);
                }
            },null);
        }
        private void LoadData(int pageSize, int pageCurrent, List<string> filter)
        {
            //查询绑定的数据
            if (pageCurrent == -1)
            {
                pageCurrent = 0;
            }
            var query = this._cdc.spGetCust_OrganizationByCondition(WebContext.Current.User.UserID, WebContext.Current.User.isSupperUser, pageSize, pageCurrent + 1, true, filter);
            query.Completed += new EventHandler(Query_Completed);
        }
        /// <summary>
        /// 对客户信息进行处理
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Query_Completed(object sender, EventArgs e)
        {
            PevPageIndex = 1;//标示触发页码改变事件执行条件
            ChannelComboBox.SelectionChanged -= ChannelComboBox_SelectionChanged;
            try
            {
                myBusyIndicator.IsBusy = true;
                InvokeOperation<List<spGetCust_OrganizationByCondition_Result>> result = (InvokeOperation<List<spGetCust_OrganizationByCondition_Result>>)sender;
                if (result.HasError)
                {
                    ErrorWindow.CreateNew(result.Error.InnerException);
                }
                else if (result.IsComplete)
                {
                    List<spGetCust_OrganizationByCondition_Result> tempcos = result.Value;
                    CustInfoView.Clear();
                    foreach (spGetCust_OrganizationByCondition_Result tempco in tempcos)
                    {
                        Cust_OrganizationWithCP tempcowcp = new Cust_OrganizationWithCP();
                        tempcowcp.CustOrganization = tempco;
                        tempcowcp.AllowOpen = this._allowOpen;
                        tempcowcp.ModuleID = this._moduleID;
                        tempcowcp.ModulePath = this._modulePath;
                        tempcowcp.ThisPage = this;
                        CustInfoView.Add(tempcowcp);
                    }
                    ListDataGrid.ItemsSource = CustInfoView;
                    ChannelComboBox.SelectionChanged += ChannelComboBox_SelectionChanged;
                    //读取联系人信息
                    GetConnectionPerson();
                    myBusyIndicator.IsBusy = false;
                }
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.InnerException);
            }
        }

        private void GetConnectionPerson()
        {
            List<int> allCustID = new List<int>();
            foreach (Cust_OrganizationWithCP temp in CustInfoView)
            {
                allCustID.Add(temp.CustOrganization.CustID);
            }

            if (allCustID.Count > 0)
            {
                var query = _cdc.GetConnectionPersonByCustID(allCustID);
                query.Completed += new EventHandler(ConnectionPersonQuery_Completed);
            }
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
                InvokeOperation<List<Cust_ConnectionPerson>> result = (InvokeOperation<List<Cust_ConnectionPerson>>)sender;
                if (result.HasError)
                {
                    ErrorWindow.CreateNew(result.Error.InnerException);
                }
                else if (result.IsComplete)
                {
                    if (result.Value.Count >= 1)
                    {
                        List<Cust_ConnectionPerson> tempcps= result.Value;
                        PutCPToCustList(tempcps);
                    }
                }
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.InnerException);
            }
        }

        private void PutCPToCustList(IEnumerable<Cust_ConnectionPerson> allCP)
        {
            foreach (Cust_OrganizationWithCP temp in CustInfoView)
            {
                List<Cust_ConnectionPerson> tempcps = allCP.Where(c => c.CustID == temp.CustOrganization.CustID).ToList();
                
                temp.ConnectionPerson = tempcps;
            }
        }
        #endregion

        #region 页面事件响应

        #region 工具栏处理
        private void myToolbar_ToolbarAction(object sender, ToolbarEventArgs e)
        {
            if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Create)
            {
                CustomerWindow cw = new CustomerWindow(_moduleID, Title, _modulePath, _allowOpen, -1, -2);
                cw.Unloaded += custWin_Unloaded;
                cw.IsEditor = true;
                cw.Show();
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Modify)
            {
                Cust_OrganizationWithCP selectItem = ListDataGrid.SelectedItem as Cust_OrganizationWithCP;
                CustomerWindow custWin = new CustomerWindow(_moduleID, Title, _modulePath, _allowOpen, selectItem.CustOrganization.CustID, -2);
                custWin.IsEditor = selectItem.CustOrganization.IsEditor == 1 ? true : false;
                custWin.Show();
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Delete)
            {
                Delete();
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Refresh)
            {
                myToolbar_ToolbarAction(sender, new ToolbarEventArgs(Constants.ToolbarAction.Cancel, string.Empty));
                SetPageData();
                SetButtonStatus(false);
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Export)
            {
                _cdc.ExportCustExcelFile(WebContext.Current.User.UserID, WebContext.Current.User.isSupperUser, 0, false, null,
                    s =>
                    {
                        if (!s.HasError)
                        {
                            HtmlPage.Window.Eval("window.location.href='" + s.Value + "'");
                        }
                    },null);
            }
        }

        void custWin_Unloaded(object sender, RoutedEventArgs e)
        {
            SetPageData();
        }

        /// <summary>
        /// 删除返回操作
        /// </summary>
        /// <param name="submitOperation"></param>
        private void CustDeleteCallback(SubmitOperation submitOperation)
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
            myToolbar.ExportButton.Visibility = System.Windows.Visibility.Visible;
            //初始化操作按钮状态
            SetButtonStatus(false);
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
        #endregion
        #endregion

        private void CustomerHyperLink_Click(object sender, RoutedEventArgs e)
        {
            Cust_OrganizationWithCP selectItem = ListDataGrid.SelectedItem as Cust_OrganizationWithCP;
            CustomerWindow custWin = new CustomerWindow(_moduleID, Title, _modulePath, _allowOpen, selectItem.CustOrganization.CustID, -2);
            custWin.IsEditor = selectItem.CustOrganization.IsEditor == 1 ? true : false;
            custWin.Show();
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
            PevPageIndex = 0;
            HandleConditions(false);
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
                    if (!tempcb.SelectedValue.Equals((int)0))
                    {
                        //筛选渠道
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
            if (PevPageIndex > 0)
            {
                PevPageIndex = 0;
                HandleConditions(false);
            }
        }

        //客户类别ComboBox选择事件
        private void CustomerCategoryComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            ComboBox tempcb = (ComboBox)sender;
            if (tempcb != null)
            {
                SearchConditions tempscs;
                SearchCondition tempsc;
                _customerCategorySearchCondtions = new List<SearchConditions>();
                if (tempcb.SelectedItem!= null)
                {
                    if (!tempcb.SelectedValue.ToString().Equals("-1") && !tempcb.SelectedValue.ToString().Equals("0"))
                    {
                        //筛选渠道
                        tempscs = new SearchConditions();
                        tempscs.Title = "Category";
                        tempscs.Name = "Category";
                        //添加条件
                        tempsc = new SearchCondition();
                        tempsc.Value = tempcb.SelectedValue;
                        tempscs.Conditions.Add(tempsc);

                        _customerCategorySearchCondtions.Add(tempscs);
                    }
                }
            }
            if (PevPageIndex > 0)
            {
                PevPageIndex = 0;
                HandleConditions(false);
            }
        }
        
        //服务类型ComboBox选择事件
        private void ServiceTypeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            ComboBox tempcb = (ComboBox)sender;
            if (tempcb != null)
            {
                SearchConditions tempscs;
                SearchCondition tempsc;
                _customerServiceTypeSearchCondtions = new List<SearchConditions>();
                if (tempcb.SelectedItem != null)
                {
                    if (!tempcb.SelectedValue.ToString().Equals("-1"))
                    {
                        //筛选渠道
                        tempscs = new SearchConditions();
                        tempscs.Title = "ServiceType";
                        tempscs.Name = "ServiceType";
                        //添加条件
                        tempsc = new SearchCondition();
                        tempsc.Value = tempcb.SelectedValue;
                        tempscs.Conditions.Add(tempsc);
                        _customerServiceTypeSearchCondtions.Add(tempscs);
                    }
                }
            }
            if (PevPageIndex > 0)
            {
                PevPageIndex = 0;
                HandleConditions(false);
            }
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
                    if (!((string)tempcbt.SelectedValue).Equals("NoRestrictions"))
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
            }
            if (PevPageIndex > 0)
            {
                PevPageIndex = 0;
                HandleConditions(false);
            }
        }

        private void CustSearchBox_SelectionChanged(object sender, SearchConditionsEventArgs e)
        {
            List<SearchConditions> tempscsr = e.SearchConditions;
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
            PevPageIndex = 0;
            HandleConditions(false);
        }

        #endregion

        #region 页面处理方法

        
        //添加筛选分类条件
        private void AddSearchConditions()
        {
            SearchConditions tempscs=null;
            SearchCondition tempsc=null;
            try
            {
                _scs.Clear();

                #region //添加销售渠道分类

                //tempscs = new SearchConditions();
                //tempscs.Title = PageStrings.CustomerListPage_Channel;
                //tempscs.Name = "Channel";
                //tempscs.CanSelectMultipleItems = true;
                //_scs.Add(tempscs);
                //foreach (Cust_OrganizationWithCP tempscc in ListDataGrid.ItemsSource)
                //{
                //    string tempStr = string.Empty;
                //    int tempint = 0;

                //    //初始渠道名称
                //    if (tempscc.CustOrganization.Channel != null)
                //    {
                //        tempStr = tempscc.CustOrganization.Channel.ToString();
                //    }
                //    else
                //    {
                //        tempStr = OtherStrings.Dictionary_WordNull;
                //    }
                //    //转换渠道名称
                //    ObservableCollection<Cust_Channel> tempchs = CommonDataModel.Instance.Channel;
                //    if (tempchs != null)
                //    {
                //        Cust_Channel tempso = tempchs.SingleOrDefault(c => c.ChannelID.Equals(tempscc.CustOrganization.Channel));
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
                //        tempsc.Value = tempscc.CustOrganization.Channel;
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
                #region //添加业务人员分类
                if (WebContext.Current.User.isSupperUser)
                {
                    _scs = sf.AddSalesSearchConditions("Sales", _scs, tempscs, tempsc);
                }
                #endregion
                #region //添加组织形式分类
                _scs = sf.AddOrganizationTypeSearchConditions(_scs, tempscs, tempsc);
                #endregion
                #region //添加所属行业分类
                _scs = sf.AddTradeSearchConditions(_scs, tempscs, tempsc);
                #endregion
                #region //添加创建时间分类
                tempscs = new SearchConditions();
                tempscs.Title = PageStrings.CustomerListPage_EstablishTime;
                tempscs.Name = "date";
                tempscs.CanSelectMultipleItems = true;
                _scs.Add(tempscs);
                if (CustInfoView.Count > 0)
                {
                    int tempint = 0;
                    DateTime minDate = new DateTime();
                    DateTime maxDate = new DateTime();
                    DateTime? tempminDate = new DateTime?();
                    DateTime? tempmaxDate = new DateTime?();
                    List<DateTime> allDate = new List<DateTime>();
                    tempminDate = (DateTime?)CustInfoView.Min(c => c.CustOrganization.CreateTime);
                    tempmaxDate = (DateTime?)CustInfoView.Max(c => c.CustOrganization.CreateTime);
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
                        if (sf.ConditionContains(_scs[tempint].Conditions, tempsc.ValueCaption, tempsc.ToValueCaption) == -1)
                        {
                            _scs[tempint].Conditions.Add(tempsc);
                        }

                        foreach (Cust_OrganizationWithCP tempco in CustInfoView)
                        {
                            if (tempco.CustOrganization.CreateTime != null)
                            {
                                string tempStr = ((DateTime)tempco.CustOrganization.CreateTime).Year.ToString();
                                DateTime tempDate = new DateTime(((DateTime)tempco.CustOrganization.CreateTime).Year, 1, 1);

                                tempStr = tempStr + PageStrings.FileSearchPage_WordYear;

                                int tempCindex = sf.ConditionContains(_scs[tempint].Conditions, tempStr, "");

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

                CustSearchBox.Conditions = _scs;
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
            if (_departmentSearchConditions != null)
            {
                conditions.AddRange(_departmentSearchConditions);
            }
            if (_channelSearchConditions != null)
            {
                conditions.AddRange(_channelSearchConditions);
            }
            if (_searchConditions != null)
            {
                conditions.AddRange(_searchConditions);
            }
            if (_customerCategorySearchCondtions != null)
            {
                conditions.AddRange(_customerCategorySearchCondtions);
            }
            if (_customerServiceTypeSearchCondtions != null)
            {
                conditions.AddRange(_customerServiceTypeSearchCondtions);
            }
            foreach (SearchConditions tempr in conditions)
            {
                switch (tempr.Name)
                {
                    case "Name":
                        filters.Add(sf.FilterCombination("Name:", tempr.Conditions));
                        break;
                    case "Department":
                        filters.Add(sf.FilterCombination("OrganizationType:", tempr.Conditions));
                        break;
                    case "Channel":
                        filters.Add(sf.FilterCombination("Channel:", tempr.Conditions));
                        break;
                    case "Category":
                        filters.Add(sf.FilterCombination("CustomerCategory:", tempr.Conditions));
                        break;
                    case "ServiceType":
                        filters.Add(sf.FilterCombination("CustomerType:", tempr.Conditions));
                        break;
                    case "Sales":
                        filters.Add(sf.FilterCombination("Sales:", tempr.Conditions));
                        break;
                    case "OrganizationType":
                        filters.Add(sf.FilterCombination("OrganizationType:", tempr.Conditions));
                        break;
                    case "Trade":
                        filters.Add(sf.FilterCombination("Trade:", tempr.Conditions));
                        break;
                    case "date":
                        filters.Add(sf.FilterCombination("CreateTime:", tempr.Conditions));
                        break;
                }
            }
            //if (!WebContext.Current.User.isSupperUser)
            //{
            //    filters.Add("Sales|or:" + WebContext.Current.User.UserID);
            //}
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
        void Delete()
        {
            if (ListDataGrid.SelectedItem != null)
            {
                MessageBoxResult result = MessageBox.Show(string.Format(PageStrings.SalesChannelListPage_DeleteingItem, (ListDataGrid.SelectedItem as Cust_OrganizationWithCP).CustOrganization.Name), OtherStrings.MessageBox_Title, MessageBoxButton.OKCancel);
                if (result == MessageBoxResult.OK)
                {
                    spGetCust_OrganizationByCondition_Result so = (ListDataGrid.SelectedItem as Cust_OrganizationWithCP).CustOrganization;
                    if (so != null)
                    {
                        _proceduredc.DeleteProcedure("Cust_Organization", so.CustID," and CustID=" + so.CustID, lo =>
                        {
                            if (lo.IsComplete)
                            {
                                if (lo.Value)
                                {
                                    MessageBox.Show(PageStrings.CustomerPage_DeleteSuccess);
                                    HandleConditions(false);
                                }
                                else
                                {
                                    MessageBox.Show(PageStrings.CustomerListPage_Reduplicate);
                                }
                            }
                        }, null);
                    }
                }
            }
        }
        void imgShare_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            Cust_OrganizationWithCP selectItem = ListDataGrid.SelectedItem as Cust_OrganizationWithCP;
            if (selectItem != null)
            {
                Windows.ShareWindow window = new Windows.ShareWindow(selectItem.CustOrganization.CustID, Windows.ShareTable.CustOrganization);
                window.Show();
            }
        }
        void Menu_RemoveItem(object sender, MouseButtonEventArgs e)
        {
            Delete();
        }
        void Menu_ModifyItem(object sender, MouseButtonEventArgs e)
        {
            Cust_OrganizationWithCP selectItem = ListDataGrid.SelectedItem as Cust_OrganizationWithCP; if (selectItem != null)
            {
                CustomerWindow custWin = new CustomerWindow(_moduleID, Title, _modulePath, _allowOpen, selectItem.CustOrganization.CustID, -2);
                custWin.IsEditor = selectItem.CustOrganization.IsEditor == 1 ? true : false;
                custWin.Show();
            }
        }
        #endregion

        SageLightPopupMenu popupMenu;
        private void imgMenu_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            //点击菜单按钮时，加载按钮，弹出菜单
            popupMenu = lstPopupMenu;
            popupMenu.Items.Clear();
            if (WebContext.Current.User.isSupperUser)
            {
                MenuSettings.AddItemToMenus(popupMenu, 0, "ShareItemMenu", "共享设置", false, imgShare_MouseLeftButtonUp, "/Assets/Resources/Icons/MenuIcon/Increase.png");
                MenuSettings.AddItemToMenus(popupMenu, 1, "ModifyItemMenu", "修    改", false, Menu_ModifyItem, "/Assets/Resources/Icons/ActionIcon/edit.png");
                MenuSettings.AddItemToMenus(popupMenu, 2, "RemoveItemMenu", "删    除", false, Menu_RemoveItem, "/Assets/Resources/Icons/ActionIcon/delete.png");
                if (popupMenu.Items.Count > 0)
                {
                    popupMenu.TriggerLeftClick(sender, sender, e);
                }
            }
            else
            {
                Cust_OrganizationWithCP selectItem = ListDataGrid.SelectedItem as Cust_OrganizationWithCP;
                if (selectItem != null && selectItem.CustOrganization!=null)
                {
                    if (selectItem.CustOrganization.IsEditor == 1)
                    {
                        MenuSettings.AddItemToMenus(popupMenu, 0, "ShareItemMenu", "共享设置", false, imgShare_MouseLeftButtonUp, "/Assets/Resources/Icons/MenuIcon/Increase.png");
                        MenuSettings.AddItemToMenus(popupMenu, 1, "ModifyItemMenu", "修    改", false, Menu_ModifyItem, "/Assets/Resources/Icons/ActionIcon/edit.png");
                        MenuSettings.AddItemToMenus(popupMenu, 2, "RemoveItemMenu", "删    除", false, Menu_RemoveItem, "/Assets/Resources/Icons/ActionIcon/delete.png");
                    }
                    if (popupMenu.Items.Count > 0)
                    {
                        popupMenu.TriggerLeftClick(sender, sender, e);
                    }
                }
            }
        }
        private void ListDataPager_PageIndexChanged(object sender, EventArgs e)
        {
            if (PevPageIndex>0)
            {
                HandleConditions(true);
            }
        }

        private void HyperlinkButton_Click(object sender, RoutedEventArgs e)
        {

        }

        private void ListDataGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (WebContext.Current.User.isSupperUser)
            {
                SetButtonStatus(true);
            }
            else
            {
                Cust_OrganizationWithCP selectItem = ListDataGrid.SelectedItem as Cust_OrganizationWithCP;
                if (selectItem != null && selectItem.CustOrganization != null)
                {
                    if (selectItem.CustOrganization.IsEditor == 1)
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
    }

    public class Cust_OrganizationWithCP : INotifyPropertyChanged
    {
        private List<Cust_ConnectionPerson> _connectionPerson;
        public List<Cust_ConnectionPerson> ConnectionPerson
        {
            get { return _connectionPerson; }
            set 
            {
                _connectionPerson = value;
                NotifyPropertyChanged("ConnectionPerson");
            }
        }

        private spGetCust_OrganizationByCondition_Result _custOrganization;
        public spGetCust_OrganizationByCondition_Result CustOrganization
        {
            get { return _custOrganization; }
            set { _custOrganization = value; }
        }

        private string _moduleID = string.Empty;
        public string ModuleID
        {
            get { return _moduleID; }
            set { _moduleID = value; }
        }

        private string _modulePath = string.Empty;
        public string ModulePath
        {
            get { return _modulePath; }
            set { _modulePath = value; }
        }

        private bool _allowOpen = false;
        public bool AllowOpen
        {
            get { return _allowOpen; }
            set { _allowOpen = value; }
        }

        private Page _thisPage;
        public Page ThisPage
        {
            get { return _thisPage; }
            set { _thisPage = value; }
        }

        public Cust_OrganizationWithCP()
        {
            
        }

        #region INotifyPropertyChanged Members
        private void NotifyPropertyChanged(string prop)
        {
            if (PropertyChanged != null)
            {
                PropertyChanged(this, new PropertyChangedEventArgs(prop));
            }
        }
        public event PropertyChangedEventHandler PropertyChanged;
        #endregion
    }
}
