using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Net;
using System.ServiceModel.DomainServices.Client;
using System.Text;
using System.Windows;
using System.Windows.Browser;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Navigation;
using SageLightApplication.Assets.Resources;
using SageLightApplication.Controls;
using SageLightApplication.Helpers;
using SageLightApplication.Lib.Definitions;
using SageLightApplication.Lib.Helper;
using SageLightApplication.Models;
using SageLightApplication.Web.Models;
using SageLightApplication.Web.Services;
using SageLightApplication.Windows;
using SageLightApplication.Views.ProjectManagement;
using System.ComponentModel;

namespace SageLightApplication.Views.FinanceManagement
{
    public partial class ProFinanceDataSummaryPage : UserControl
    {        
        #region 属性定义
        private SearchFilter sf = new SearchFilter();
        public string ModuleID = string.Empty;
        public string ModulePath = string.Empty;
        public bool AllowOpen = false;
        private FinanceDomainContext _financeContext = new FinanceDomainContext();
        private CustomerDomainContext _cdc = new CustomerDomainContext();
        private ProjectDomainContext _pdc = new ProjectDomainContext();
        private List<int> _selectedDeleteID = new List<int>();
        private int PevPageIndex = 0;
        public int PageSize
        {
            get
            {
                return int.Parse(PageStrings.SageLightPager_Size);
            }
        }

        //合同详细信息既是合同已收信息
        public ObservableCollection<Fina_HasReceived> _contractDetailList =
                new ObservableCollection<Fina_HasReceived>();
        //合同已付信息
        public ObservableCollection<Fina_HasPayable> _finaReceiveList =
                new ObservableCollection<Fina_HasPayable>();

        private ObservableCollection<ContractProFinance> _financeCollection = new ObservableCollection<ContractProFinance>();
        /// <summary>
        /// DataGrid的源
        /// </summary>
        public ObservableCollection<ContractProFinance> FinanceCollection
        {
            get { return _financeCollection; }
            set { _financeCollection = value; }
        }
        private PagedCollectionView _pagerSource;
        /// <summary>
        /// 分页控件的源
        /// </summary>
        public PagedCollectionView PagerSource
        {
            get { return _pagerSource; }
            set { _pagerSource = value; }
        }
        //结算状态
        private int _balanceAccounts = 0;
        //回款状态
        private int _receivedPayments = 0;
        //超级管理员
        private bool _isSupperUser;
        public bool IsSupperUser
        {
            get { return _isSupperUser; }
            set { _isSupperUser = value; }
        }
        //是否具有结算角色
        private bool _isBalanceUser;

        public bool IsBalanceUser
        {
            get { return _isBalanceUser; }
            set { _isBalanceUser = value; }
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
                else if (CommonDataModel.Instance.Accounting.FirstOrDefault(it => it.UserID == WebContext.Current.User.UserID) != null)
                {
                    _isAllSelectData = true;
                }
                else if (CommonDataModel.Instance.Cashier.FirstOrDefault(it => it.UserID == WebContext.Current.User.UserID) != null)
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
        #endregion

        #region 页面初始化及构造函数
        public ProFinanceDataSummaryPage()
        {
            InitializeComponent();
            this.DataContext = this;
            _isSupperUser = WebContext.Current.User.isSupperUser;
            _isBalanceUser = WebContext.Current.User.isBalanceUser;
        }

        private void Control_Loaded(object sender, RoutedEventArgs e)
        {
            //基本信息绑定
            List<Sys_FileDictionary> tempFD = new List<Sys_FileDictionary>();
            Sys_FileDictionary fd = new Sys_FileDictionary();
            fd.Name = OtherStrings.Dictionary_DefaultItem;
            tempFD.Add(fd);
            foreach (Sys_FileDictionary or in DictionaryModel.Instance.ServiceSystemLevel2)
            {
                tempFD.Add(or);
            }
            ServiceComboBox.ItemsSource = tempFD;
            ServiceComboBox.SelectedIndex = 0;

            List<Sys_ProjectDictionary> tempSP = new List<Sys_ProjectDictionary>();
            Sys_ProjectDictionary sp = new Sys_ProjectDictionary();
            sp.Name = OtherStrings.Dictionary_DefaultItem;
            tempSP.Add(sp);
            foreach (Sys_ProjectDictionary or in DictionaryModel.Instance.ProjectStatus)
            {
                tempSP.Add(or);
            }
            StatusComboBox.ItemsSource = tempSP;
            StatusComboBox.SelectedIndex = 0;

            ObservableCollection<Sys_Institution> insList = new ObservableCollection<Sys_Institution>();
            Sys_Institution ins = new Sys_Institution();
            ins.Name = ControlStrings.SearchBox_NoRestrictions;
            insList.Add(ins);
            foreach (Sys_Institution s in CommonDataModel.Instance.Institution)
            {
                insList.Add(s);
            }
            InstitutionComboBox.ItemsSource = insList;
            InstitutionComboBox.SelectedIndex = 0;

            ObservableCollection<string> strList = new ObservableCollection<string>();
            strList.Add(ControlStrings.SearchBox_NoRestrictions);
            foreach (string s in CommonDataModel.Instance.Annual)
            {
                strList.Add(s);
            }
            AnnualComboBox.ItemsSource = strList;
            AnnualComboBox.SelectedIndex = 0;

            ObservableCollection<Sys_Organization> tempCO = new ObservableCollection<Sys_Organization>();
            Sys_Organization tempOr = new Sys_Organization();
            tempOr.OrganizationID = "No";
            tempOr.Name = OtherStrings.Dictionary_DefaultItem;
            tempCO.Add(tempOr);
            foreach (Sys_Organization or in CommonDataModel.Instance.Organization)
            {
                tempCO.Add(or);
            }
            DepartmentComboBox.ItemsSource = tempCO;
            DepartmentComboBox.SelectedValue = 0;

            //人员绑定
            ObservableCollection<Sys_User> saList = new ObservableCollection<Sys_User>();
            Sys_User userDef = new Sys_User();
            userDef.Name = OtherStrings.Dictionary_DefaultItem;
            saList.Add(userDef);
            foreach (Sys_User s in CommonDataModel.Instance.SalesUser)
            {
                saList.Add(s);
            }
            SalesComboBox.ItemsSource = saList;
            SalesComboBox.SelectedIndex = 0;

            ObservableCollection<Sys_User> pmList = new ObservableCollection<Sys_User>();
            pmList.Add(userDef);
            foreach (Sys_User s in CommonDataModel.Instance.PmUser)
            {
                pmList.Add(s);
            }
            PMCombobox.ItemsSource = pmList;
            PMCombobox.SelectedIndex = 0;

            ObservableCollection<Sys_User> asList = new ObservableCollection<Sys_User>();
            userDef.Name = OtherStrings.Dictionary_DefaultItem;
            asList.Add(userDef);
            foreach (Sys_User s in CommonDataModel.Instance.AssistantUser)
            {
                asList.Add(s);
            }
            AssistantComboBox.ItemsSource = asList;
            AssistantComboBox.SelectedIndex = 0;

            ObservableCollection<Sys_User> atList = new ObservableCollection<Sys_User>();
            userDef.Name = OtherStrings.Dictionary_DefaultItem;
            atList.Add(userDef);
            foreach (Sys_User s in CommonDataModel.Instance.ActiveUser)
            {
                atList.Add(s);
            }
            CreateUserComboBox.ItemsSource = atList;
            CreateUserComboBox.SelectedIndex = 0;


            SGComboBoxBinding binding = new SGComboBoxBinding(ChannelComboBox, WindowSourceType.channel, true);
            binding.SetChannelComboBoxData();

            List<string> yesNO = new List<string>();
            yesNO.Add("不限");
            yesNO.Add("有");
            yesNO.Add("没有");
            RealCollectedCombobox.ItemsSource = yesNO;
            PerformaceCombobox.ItemsSource = yesNO;

            //初始化时间
            //BeginDate1.SelectedDate = DateTime.Parse(PageStrings.SearchFilter_BeginDate);
            //BeginDate2.SelectedDate = DateTime.Parse(PageStrings.SearchFilter_EndDate);
            //CompleteDate1.SelectedDate = DateTime.Parse(PageStrings.SearchFilter_BeginDate);
            //CompleteDate2.SelectedDate = DateTime.Parse(PageStrings.SearchFilter_EndDate);
            //FinishDate1.SelectedDate = DateTime.Parse(PageStrings.SearchFilter_BeginDate);
            //FinishDate2.SelectedDate = DateTime.Parse(PageStrings.SearchFilter_EndDate);

            SetToolbar();
            HandleData(false);
            this.ProjectToolbar.BBSButton.Visibility = Visibility.Collapsed;
            ProjectToolbar.CollapsedAllButton();
            ProjectToolbar.RefreshButton.Visibility = Visibility.Visible;
            ProjectToolbar.ExportButton.Visibility = Visibility.Visible;
        }
        private void SetToolbar()
        {
            //隐藏操作按钮
            ProjectToolbar.CollapsedAllButton();
            bool[] _userPermissions = GetUserPermission.GetModulePermission(ModuleID);
            if (_userPermissions[1])
            {
                //新增权限
                ProjectToolbar.CreateButton.Visibility = Visibility.Visible;
            }
            if (_userPermissions[3])
            {
                //删除权限
                ProjectToolbar.DeleteButton.Visibility = Visibility.Visible;
            }
            ProjectSearchToolbar.SearchButton.Visibility = Visibility.Visible;
            ProjectToolbar.RefreshButton.Visibility = Visibility.Visible;
            // ProjectToolbar.RefreshButton.Click += new RoutedEventHandler(RefreshButton_Click);
            ProjectToolbar.ExportButton.Visibility = Visibility.Visible;

        }

        private void InitializeProjectData()
        {
            CommonDataModel.Instance.InitRegionData();
            CommonDataModel.Instance.InitOrganizationData();
            CommonDataModel.Instance.InitSysRole();
        }
        #endregion

        #region 事件执行
        //付款结算事件
        private void PayableBalanceButton_Click(object sender, RoutedEventArgs e)
        {
            ContractProFinance tempResult = this.FinanceGrid.SelectedItem as ContractProFinance;
            ContractProFinance temp = new ContractProFinance();
            //temp = Convert.ToInt32(tempResult.ProjectID);
            //temp.Name = tempResult.Name;
            //temp.HasPayableAmount = tempResult.HasPayable;
            //temp.NotPaying = tempResult.NotPayable;
            //temp.PayableAmount = tempResult.Payable;
            //SettleAccountsWindow settleWindow = new SettleAccountsWindow(temp, null);
            //settleWindow.Closing += new EventHandler<System.ComponentModel.CancelEventArgs>(settleWindow_Closing);
            //settleWindow.Show();
        }
        //子窗体关闭事件
        private void settleWindow_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (PevPageIndex > 0)
            {
                PevPageIndex = 0;
                HandleData(false);
            }
        }
        //收款结算事件
        private void RecivedBalanceButton_Click(object sender, RoutedEventArgs e)
        {
            ContractProFinance tempResult = this.FinanceGrid.SelectedItem as ContractProFinance;
            ContractProFinance temp = new ContractProFinance();
            //temp.ContractID = Convert.ToInt32(tempResult.ContractID);
            //temp.Name = tempResult.Name;
            //temp.HasReceivedAmount = tempResult.HasAmount;
            //temp.NotPaying = tempResult.NotHasAmount;
            //temp.ReceivedBalanceAmount = tempResult.RecivedBalanceAmount;
            //SettleAccountsWindow settleWindow = new SettleAccountsWindow(null, temp);
            //settleWindow.Closing += new EventHandler<System.ComponentModel.CancelEventArgs>(settleWindow_Closing);
            //settleWindow.Show();
        }
        //付款超链接结算加载
        private void PayableBalanceButton_Loaded(object sender, RoutedEventArgs e)
        {
            if (_isBalanceUser)
            {
                HyperlinkButton hplBtn = sender as HyperlinkButton;
                decimal payMoney;
                if (!decimal.TryParse(hplBtn.Tag.ToString(), out payMoney))
                {
                    payMoney = 0;
                }
                if (payMoney > 0)
                {
                    hplBtn.IsEnabled = true;
                }
            }
        }
        //收款结算超链接加载
        private void RecivedBalanceButton_Loaded(object sender, RoutedEventArgs e)
        {
            if (_isSupperUser)
            {
                HyperlinkButton hplBtn = sender as HyperlinkButton;
                decimal payMoney;
                if (!decimal.TryParse(hplBtn.Tag.ToString(), out payMoney))
                {
                    payMoney = 0;
                }
                if (payMoney > 0)
                {
                    hplBtn.IsEnabled = true;
                }
            }
        }
        private void ProjectToolbar_ToolbarAction(object sender, ToolbarEventArgs e)
        {
            if (e.ToolbarAction == Constants.ToolbarAction.Refresh)
            {
                if (PevPageIndex > 0)
                {
                    PevPageIndex = 0;
                    HandleData(false);
                }
            }
            else if (e.ToolbarAction == Constants.ToolbarAction.Export)
            {
                _financeContext.ExportProFinanceExcelFile(WebContext.Current.User.UserID, 
                    WebContext.Current.User.isSupperUser, GetFilters(), string.Empty, string.Empty,
                    s =>
                    {
                        if (!s.HasError)
                        {
                            HtmlPage.Window.Eval("window.location.href='" + s.Value + "'");
                        }
                    }, null);
            }
        }

        private void FinanceSearchToolbar_ToolbarAction(object sender, ToolbarEventArgs e)
        {
            if (e.ToolbarAction == Constants.ToolbarAction.Search)
            {
                if (PevPageIndex > 0)
                {
                    PevPageIndex = 0;
                    HandleData(false);
                }
            }
        }
        
        //加载Datatemplate数据集，加载应收信息列表
        private void FinanceGrid_LoadingRowDetails(object sender, DataGridRowDetailsEventArgs e)
        {
            if ((e.DetailsElement as TabControl).SelectedContent != null)
            {
                int? PID = ((e.DetailsElement as TabControl).DataContext as ContractProFinance).ProjectID;
                //已付详细信息
                LoadOperation<spGetProject_PayableInfoByCondition_Result> lo = _financeContext.Load(this._financeContext.GetProject_PayableInfoByConditionQuery((int)PID));
                lo.Completed += (s, ev) =>
                {
                    IEnumerator<spGetProject_PayableInfoByCondition_Result> ie = lo.Entities.GetEnumerator();
                    if (lo.Entities.Count() > 0)
                    {
                        ObservableCollection<spGetProject_PayableInfoByCondition_Result> RealPayableList = new ObservableCollection<spGetProject_PayableInfoByCondition_Result>();
                        while (ie.MoveNext())
                        {
                            RealPayableList.Add(ie.Current);
                        }
                        (((e.DetailsElement as TabControl).Items[1] as TabItem).Content as DataGrid).ItemsSource  = RealPayableList;
                    }
                };
                //已收详细信息
                LoadOperation<spGetHasRevicedByProjectID_Result> lor = this._financeContext.Load(this._financeContext.GetContractAmountByProjectIDQuery((int)PID)); ;
                lor.Completed += (s, ev) =>
                {
                    IEnumerator<spGetHasRevicedByProjectID_Result> ie = lor.Entities.GetEnumerator();
                    if (lo.Entities.Count() > 0)
                    {
                        ObservableCollection<spGetHasRevicedByProjectID_Result> _realCollectionList = new ObservableCollection<spGetHasRevicedByProjectID_Result>();
                        while (ie.MoveNext())
                        {
                            _realCollectionList.Add(ie.Current);
                        }
                        (((e.DetailsElement as TabControl).Items[0] as TabItem).Content as DataGrid).ItemsSource = _realCollectionList;
                    }
                };
            }
        }

        //加载已付信息数据集
        private void HasPayableDataGrid_Loaded(object sender, RoutedEventArgs e)
        {
            int projectID = 0;
            projectID = Convert.ToInt32((FinanceGrid.SelectedItem as ContractProFinance).ProjectID);
            LoadOperation<Fina_HasPayable> lo = _financeContext.Load(this._financeContext.GetProFina_HasPayableByProjectIDQuery(projectID));
            lo.Completed += (s, ev) =>
            {
                IEnumerator<Fina_HasPayable> ie = lo.Entities.GetEnumerator();
                _contractDetailList.Clear();
                while (ie.MoveNext())
                {
                    _finaReceiveList.Add(ie.Current);
                }
                (sender as DataGrid).ItemsSource = _finaReceiveList;
            };
        }
        #endregion

        #region 功能方法
        private List<string> GetFilters()
        {
            List<string> filters = new List<string>();
            filters.Clear();
            string name = ProjectSearchToolbar.SearchText.Text.Trim();
            if (!string.IsNullOrEmpty(name))
            {
                filters.Add("Name:" + name);
            }
            if (InstitutionComboBox.SelectedItem != null && Int16.Parse(InstitutionComboBox.SelectedValue.ToString()) != 0)
            {
                Int16 institutionID = InstitutionComboBox.SelectedItem == null ? (Int16)0 : Int16.Parse(InstitutionComboBox.SelectedValue.ToString());
                filters.Add("InstitutionID:" + institutionID);
            }
            if (AnnualComboBox.SelectedItem != null && AnnualComboBox.SelectedValue.ToString() != PageStrings.ComboBoxFirstItem)
            {
                string annual = AnnualComboBox.SelectedItem == null ? string.Empty : AnnualComboBox.SelectedValue.ToString();
                filters.Add("Annual:" + annual);
            }
            if (ServiceComboBox.SelectedItem != null && int.Parse(ServiceComboBox.SelectedValue.ToString()) != 0)
            {
                int serviceID = ServiceComboBox.SelectedItem == null ? (int)0 : int.Parse(ServiceComboBox.SelectedValue.ToString());
                filters.Add("ServiceTypeID:" + serviceID);
            }
            if (SunServiceComboBox.SelectedItem != null && int.Parse(SunServiceComboBox.SelectedValue.ToString()) != 0)
            {
                int sunServiceID = SunServiceComboBox.SelectedItem == null ? (int)0 : int.Parse(SunServiceComboBox.SelectedValue.ToString());
                filters.Add("SunServiceTypeID|Sum:" + sunServiceID);
            }
            if (StatusComboBox.SelectedItem != null && Int16.Parse(StatusComboBox.SelectedValue.ToString()) != 0)
            {
                Int16 status = StatusComboBox.SelectedItem == null ? (Int16)0 : Int16.Parse(StatusComboBox.SelectedValue.ToString());
                filters.Add("Status:" + status);
            }
            if (SalesComboBox.SelectedItem != null && int.Parse(SalesComboBox.SelectedValue.ToString()) != 0)
            {
                int saleUser = SalesComboBox.SelectedItem == null ? (int)0 : int.Parse(SalesComboBox.SelectedValue.ToString());
                filters.Add("SalesUserID:" + saleUser);
            }
            if (PMCombobox.SelectedItem != null && int.Parse(PMCombobox.SelectedValue.ToString()) != 0)
            {
                int pmUser = PMCombobox.SelectedItem == null ? (int)0 : int.Parse(PMCombobox.SelectedValue.ToString());
                filters.Add("PMUserID:" + pmUser);
            }
            if (AssistantComboBox.SelectedItem != null && int.Parse(AssistantComboBox.SelectedValue.ToString()) != 0)
            {
                int assistantUser = AssistantComboBox.SelectedItem == null ? (int)0 : int.Parse(AssistantComboBox.SelectedValue.ToString());
                filters.Add("AssistantUserIDs:" + assistantUser);
            }
            if (CreateUserComboBox.SelectedItem != null && int.Parse(CreateUserComboBox.SelectedValue.ToString()) != 0)
            {
                int createUser = CreateUserComboBox.SelectedItem == null ? (int)0 : int.Parse(CreateUserComboBox.SelectedValue.ToString());
                filters.Add("CreateUserID:" + createUser);
            }
            if (ChannelComboBox.SelectedItem != null && int.Parse(ChannelComboBox.SelectedValue.ToString()) != 0)
            {
                int channelID = ChannelComboBox.SelectedItem == null ? (int)0 : int.Parse(ChannelComboBox.SelectedValue.ToString());
                filters.Add("ChannelID:" + channelID);
            }
            string orgid = string.Empty;
            if (DepartmentComboBox.SelectedItem != null)
            {
                if ((DepartmentComboBox.SelectedItem as Sys_Organization).OrganizationID != "No")
                {
                    orgid = (DepartmentComboBox.SelectedItem as Sys_Organization).OrganizationID;
                    filters.Add("OrganizationID:" + orgid);
                }
            }
            Lib.Converters.DateConverter cv = new Lib.Converters.DateConverter();
            if (BeginDate1.SelectedDate != null && BeginDate2.SelectedDate != null)
            {
                DateTime beginDate1 = (DateTime)BeginDate1.SelectedDate;
                DateTime beginDate2 = (DateTime)BeginDate2.SelectedDate;
                filters.Add("BeginTime|DateArea:" + cv.ConvertDBTime(beginDate1) + "," + cv.ConvertDBTime(beginDate2));
            }
            //if (CompleteDate1.SelectedDate != null && CompleteDate2.SelectedDate != null)
            //{
            //    DateTime completeDate1 = (DateTime)CompleteDate1.SelectedDate;
            //    DateTime completeDate2 = (DateTime)CompleteDate2.SelectedDate;
            //    filters.Add("CompleteTime|DateArea:" + cv.ConvertDBTime(completeDate1) + "," + cv.ConvertDBTime(completeDate2));
            //}
            //if (FinishDate1.SelectedDate != null && FinishDate2.SelectedDate != null)
            //{
            //    DateTime finishDate1 = (DateTime)FinishDate1.SelectedDate;
            //    DateTime finishDate2 = (DateTime)FinishDate2.SelectedDate;
            //    filters.Add("FinishTime|DateArea:" + cv.ConvertDBTime(finishDate1) + "," + cv.ConvertDBTime(finishDate2));
            //}
            if (PerformaceCombobox.SelectedItem != null && (PerformaceCombobox.SelectedItem as string) != "不限")
            {
                filters.Add("IsPerformance:" + (PerformaceCombobox.SelectedItem as string));
            }
            return filters;
        }
        public string GetSumFilter()
        {
            string sumfilter = " HAVING 1=1 ";
            string sumfilter1 = " HAVING 1=1 ";
            if (SunServiceComboBox.SelectedItem != null && int.Parse(SunServiceComboBox.SelectedValue.ToString()) != 0)
            {
                int sunServiceID = SunServiceComboBox.SelectedItem == null ? (int)0 : int.Parse(SunServiceComboBox.SelectedValue.ToString());
                sumfilter += " AND a.ProjectID in (select ProjectID from Proj_ReportInfo where SunServiceTypeID ='" + sunServiceID + "')";
                sumfilter1 += " AND a1.ProjectID in (select ProjectID from Proj_ReportInfo where SunServiceTypeID ='" + sunServiceID + "')";
            }
            if (RealCollectedCombobox.SelectedItem != null && (RealCollectedCombobox.SelectedItem as string) != "不限")
            {
                if ((RealCollectedCombobox.SelectedItem as string) == "有")
                {
                    sumfilter = sumfilter + " and sum(c.Amount) > 0 ";
                }
                else
                {
                    sumfilter = sumfilter + " and (sum(c.Amount) = 0  or sum(c.Amount) is null)";
                }
            }           
            return sumfilter + "&" + sumfilter1;
        }
        //处理筛选条件
        private void HandleData(bool isPagerChanged)
        {
            List<string> filters = GetFilters();
            string sumfilter = GetSumFilter();
            if (!isPagerChanged)
            {
                DataPagerBindView(filters);
                LoadSumData(filters, sumfilter);
            }
            LoadData(this.ProjectDataPager.PageIndex, filters, sumfilter);
        }

        private void LoadSumData(List<string> filters, string sumfilter)
        {
            string[] SumArray = sumfilter.Split('&');
            _financeContext.GetSumDataByFilter("project", WebContext.Current.User.UserID, IsAllSelectData, filters, SumArray[0], lo =>
            {
                if (lo.IsComplete)
                {
                    GetSumData_Result result = lo.Value;
                    if (result != null)
                    {
                        ReceivedTextBlock.Text = (result.AccountReceiveable ?? 0).ToString("0.00");//应收
                        HasReceivedTextBlock.Text = (result.HasAmount ?? 0).ToString("0.00");//已收
                        NoHasReceivedTextBlock.Text = (result.NotHasAmount ?? 0).ToString("0.00");//未收
                        PayableTextBlock.Text = (result.Payable ?? 0).ToString("0.00");//应付
                        HasPayabledTextBlock.Text = (result.HasPayable ?? 0).ToString("0.00");//已付
                        NoHasPayabledTextBlock.Text = (result.NotPayable ?? 0).ToString("0.00");//未付
                        ProfitTextBlock.Text = (result.Profit ?? 0).ToString("0.00");//利润
                    }
                }
            }, null);
        }
        private void DataPagerBindView(List<string> filters)
        {
            //查询该条件下所有数据量
            this._pdc.GetPagerItemsCountByFilter(IsAllSelectData, WebContext.Current.User.UserID, filters, c =>
            {
                if (c.IsComplete)
                {
                    List<int> _pageTotalList = new List<int>();
                    for (int i = 0; i < c.Value; i++)
                    {
                        _pageTotalList.Add(i);
                    }
                    _pagerSource = new PagedCollectionView(_pageTotalList);
                    ProjectDataPager.Source = _pagerSource;
                    ProjectDataPager.PageSize = PageSize;
                    DataAccountText.Text = string.Format(OtherStrings.ListAccountString, _pageTotalList.Count);
                    this.ProjectDataPager.PageIndexChanged+=ProjectDataPager_PageIndexChanged;
                }
            }, null);
        }
        private void LoadData(int pageCurrent, List<string> filters, string sumfilter)
        {
            //查询绑定的数据
            if (pageCurrent == -1)
            {
                pageCurrent = 0;
            }
            string[] SumArray = sumfilter.Split('&');
            var load = _financeContext.Load(_financeContext.GetProFinanceListByConditionQuery(WebContext.Current.User.UserID, IsAllSelectData, true, PageSize, pageCurrent + 1, filters, SumArray[0], string.Empty));
            load.Completed += new EventHandler(load_Completed);
        }

        void load_Completed(object sender, EventArgs e)
        {
            PevPageIndex = 1;
            try
            {
                LoadOperation<spGetProFinanceListByCondition_Result> result = (LoadOperation<spGetProFinanceListByCondition_Result>)sender;
                this._financeCollection.Clear();
                IEnumerator<spGetProFinanceListByCondition_Result> ie = result.Entities.GetEnumerator();
                while (ie.MoveNext())
                {
                    this._financeCollection.Add( ConvertProFinance(ie.Current));
                }
                FinanceGrid.ItemsSource = _financeCollection;
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.Message);
            }
            myBusyIndicator.IsBusy = false;
        }
        #endregion

        private void ProjectDataPager_PageIndexChanged(object sender, EventArgs e)
        {
            if (PevPageIndex > 0)
            {
                HandleData(true);
            }
        }

        //服务体系二级
        private ObservableCollection<Sys_FileDictionary> _sunServiceList;
        public ObservableCollection<Sys_FileDictionary> SunServiceList
        {
            get
            {
                if (_sunServiceList == null)
                    _sunServiceList = new ObservableCollection<Sys_FileDictionary>();
                return _sunServiceList;
            }
        }
        private void ProjectSearchToolbar_ToolbarAction(object sender, ToolbarEventArgs e)
        {
            if (e.ToolbarAction == Constants.ToolbarAction.Search)
            {
                PevPageIndex = 0;
                HandleData(false);
            }
        }
        private void ServiceCombox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ServiceComboBox.SelectedItem != null)
            {
                int serviceID = (int)ServiceComboBox.SelectedValue;
                this._sunServiceList.Clear();
                IEnumerator<Sys_FileDictionary> ie = DictionaryModel.Instance.ServiceSystemLevel3.Where(c => c.ParentID == serviceID).GetEnumerator();
                _sunServiceList.Clear();
                _sunServiceList.Add(new Sys_FileDictionary() { Name = OtherStrings.Dictionary_DefaultItem });
                while (ie.MoveNext())
                {
                    this._sunServiceList.Add(ie.Current);
                }
            }
        }

        private void checkPerformance_Checked(object sender, RoutedEventArgs e)
        {
            ContractProFinance Finance = ((Button)sender).DataContext as ContractProFinance;
            if (Finance != null)
            {
                var query = _pdc.Load(_pdc.GetProj_BaseInfoQuery().Where(it => it.ProjectID == Finance.ProjectID));
                query.Completed += (s, ev) =>
                {
                    LoadOperation<Proj_BaseInfo> lo = s as LoadOperation<Proj_BaseInfo>;
                    if (lo.IsComplete)
                    {
                        Proj_BaseInfo pb = lo.Entities.FirstOrDefault();
                        MessageBoxResult result = MessageBox.Show(pb.Name + ",是否改变绩效状态？", "绩效状态", MessageBoxButton.OKCancel);
                        foreach (ContractProFinance cf in _financeCollection)
                        {
                            if (cf.ProjectID == pb.ProjectID)
                            {
                                if (result == MessageBoxResult.OK)
                                {
                                    if (pb != null)
                                    {
                                        if (pb.IsPerformance ?? false)
                                        {
                                            pb.IsPerformance = false;
                                            cf.IsPerformance = false;
                                        }
                                        else
                                        {
                                            pb.IsPerformance = true;
                                            cf.IsPerformance = true;
                                        }
                                        _pdc.SubmitChanges();
                                    }
                                }
                            }
                        }
                    }
                };
            }
        }

        //void query_Completed(object sender, EventArgs e)
        //{
        //    LoadOperation<Proj_BaseInfo> lo = sender as LoadOperation<Proj_BaseInfo>;
        //    if (lo.IsComplete)
        //    {
        //        Proj_BaseInfo pb = lo.Entities.FirstOrDefault();
        //        MessageBoxResult result = MessageBox.Show(pb.Name + ",是否改变绩效状态？", "绩效状态", MessageBoxButton.OKCancel);
        //        if (result == MessageBoxResult.OK)
        //        {
        //            if (pb != null)
        //            {
        //                if (pb.IsPerformance ?? false)
        //                {
        //                    pb.IsPerformance = false;
        //                }
        //                else
        //                {
        //                    pb.IsPerformance = true;
        //                }
        //                _pdc.SubmitChanges();
        //            }
        //        }
        //    }
        //}

        private void ProjectHyperLink_Click(object sender, RoutedEventArgs e)
        {
            ProjectInfoWindow piw = new ProjectInfoWindow(DataConfigModel.Instance.ModuleIDByPage["ContractPage"], (FinanceGrid.SelectedItem as ContractProFinance).Name, "/Project/Project", true, (int)((sender as HyperlinkButton).Tag), (FinanceGrid.SelectedItem as ContractProFinance).BBSFormID, 0, 0, 0);
            piw.Show();
        }

        private ContractProFinance ConvertProFinance(spGetProFinanceListByCondition_Result result)
        {
            ContractProFinance cf = new ContractProFinance();
            cf.ProjectID = result.ProjectID;
            cf.BBSFormID = result.BBSFormID;
            cf.HasAmount = result.HasAmount;
            cf.HasPayable = result.HasPayable;
            cf.isHasPay = result.isHasPay;
            cf.isHasReciece = result.isHasReciece;
            cf.isPayBalance = result.isPayBalance;
            cf.isRecieceBalance = result.isRecieceBalance;
            cf.IsPerformance = result.IsPerformance;
            cf.Name = result.Name;
            cf.NotHasAmount = result.NotHasAmount;
            cf.NotPayable = result.NotPayable;
            cf.Payable = result.Payable;
            cf.PayableBalanceAmount = result.PayableBalanceAmount;
            cf.Profit = result.Profit;
            cf.RecivedBalanceAmount = result.RecivedBalanceAmount;
            cf.AccountReceiveable = result.AccountReceiveable;
            cf.ProjectNumber = result.ProjectNumber;
            cf.ProjectSettleID = result.ProjectSettleID;
            return cf;
        }
    }

    public class ContractProFinance : INotifyPropertyChanged
    {
        public int ProjectID { get; set; }
        public int BBSFormID { get; set; }

        public Nullable<decimal> HasAmount { get; set; }

        public Nullable<decimal> HasPayable { get; set; }

        public Nullable<int> isHasPay { get; set; }

        public Nullable<int> isHasReciece { get; set; }

        public int isPayBalance { get; set; }

        public int isRecieceBalance { get; set; }

        public string Name { get; set; }

        public Nullable<decimal> NotHasAmount { get; set; }

        public Nullable<decimal> NotPayable { get; set; }

        public Nullable<decimal> Payable { get; set; }

        public Nullable<decimal> PayableBalanceAmount { get; set; }

        public Nullable<decimal> Profit { get; set; }

        public string ProjectNumber { get; set; }
        public Nullable<Guid> ProjectSettleID { get; set; }
        public Nullable<decimal> RecivedBalanceAmount { get; set; }

        private Nullable<decimal> accountReceiveable;
        public Nullable<decimal> AccountReceiveable
        {
            get { return accountReceiveable; }
            set
            {
                accountReceiveable = value;
                NotifyPropertyChanged("AccountReceiveable");
            }
        }

        private Nullable<bool> isPerformance;
        public Nullable<bool> IsPerformance
        {
            get { return isPerformance; }
            set
            {
                isPerformance = value;
                NotifyPropertyChanged("IsPerformance");
            }
        }

        #region INotifyPropertyChanged Members
        public event PropertyChangedEventHandler PropertyChanged;
        public void NotifyPropertyChanged(string propertyName)
        {
            if (PropertyChanged != null)
            {
                PropertyChanged(this, new PropertyChangedEventArgs(propertyName));
            }
        }
        #endregion
    }
}
