using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using SageLightApplication.Lib.Definitions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Navigation;
using SageLightApplication.Assets.Resources;
using SageLightApplication.Helpers;
using SageLightApplication.Web.Services;
using SageLightApplication.Web.Models;
using System.ServiceModel.DomainServices.Client;
using System.Collections;
using SageLightApplication.Models;
using System.Windows.Input;
using SageLightApplication.Windows;


namespace SageLightApplication.Views.FinanceManagement
{
    public partial class InvoiceListPage : Page
    {
        #region 属性
        private SearchFilter sf = new SearchFilter();
        private FinanceDomainContext _fdc = new FinanceDomainContext();
        ProcedureDomainContext _pdc = new ProcedureDomainContext();
        private CustomerDomainContext _cdc = new CustomerDomainContext();
        public string _moduleID = string.Empty;
        public string _modulePath = string.Empty;
        public bool _allowOpen = false;
        private int PevPageIndex = 0;
        public int PageSize
        {
            get
            {
                return int.Parse(PageStrings.SageLightPager_Size);
            }
        }

        private FinanceDomainContext _invoiceContext = new FinanceDomainContext();
        private ObservableCollection<spGetFina_InvoiceListByCondition_Result> _invoiceCollection = new ObservableCollection<spGetFina_InvoiceListByCondition_Result>();

        public ObservableCollection<spGetFina_InvoiceListByCondition_Result> InvoiceCollection
        {
            get { return _invoiceCollection; }
            set { _invoiceCollection = value; }
        }
        List<int> _selectedDeleteID = new List<int>();
        private PagedCollectionView _pagerSource;

        public PagedCollectionView PagerSource
        {
            get { return _pagerSource; }
            set { _pagerSource = value; }
        }
        
        private double price;

        public double Price
        {
            get { return price; }
            set { price = value; }
        }
        private bool _isDeleteItem;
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

        #region 页面初始化

        public InvoiceListPage()
        {
            InitializeComponent();
            this.DataContext = this;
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

        // 页面加载
        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            InvoiceDataPager.PageSize = PageSize;
            //初始化查询条件ComboBox
            SetComboBoxInfo();
            //初始化按钮状态
            SetButtonStatus();
            //初始化收款时间
            SetToolbar();
            //初始化列表数据
            HandleData(false);
        }
        #endregion

        #region 设置控件状态
        private void SetToolbar()
        {
            //判断是否超级角色
            bool isSupperRole = false;
            if (DataConfigModel.Instance.SupperRole.ContainsKey(WebContext.Current.User.UserName))
            {
                isSupperRole = true;
            }
            InvoiceToolbar.CollapsedAllButton();
            bool[] _userPermissions = GetUserPermission.GetModulePermission(_moduleID);
            if (_userPermissions[1] || isSupperRole)
            {
                InvoiceToolbar.CreateButton.Visibility = System.Windows.Visibility.Visible;
            }
            if (_userPermissions[3] || isSupperRole)
            {
                //有删除权限
                //InvoiceToolbar.DeleteButton.Visibility = System.Windows.Visibility.Visible;
            }
            //InvoiceToolbar.BackButton.Visibility = System.Windows.Visibility.Visible;
            InvoiceToolbar.RefreshButton.Visibility = Visibility.Visible;
        }

        //设置按钮状态
        private void SetButtonStatus()
        {
            this.InvoiceToolbar.CollapsedAllButton();
            this.InvoiceToolbar.CreateButton.Visibility = Visibility.Visible;
            this.InvoiceToolbar.CreateButton.IsEnabled = true;
            //this.InvoiceToolbar.DeleteButton.Visibility = Visibility.Visible;
            this.InvoiceToolbar.DeleteButton.IsEnabled = true;
        }

        //设置ComboBox绑定数据
        private void SetComboBoxInfo()
        {
            SGComboBoxBinding binding = new SGComboBoxBinding(ContractComboBox, WindowSourceType.contract, true);
            binding.SetContractComboBoxData();
            binding = new SGComboBoxBinding(CustomerComboBox, WindowSourceType.customer, true);
            binding.SetCustomerComboBoxData();
            //机构Combox
            InstitutionComboBox.SelectionChanged -= ComboBox_SelectionChanged;
            InstitutionComboBox.ItemsSource = CommonDataModel.Instance.InstitutionForSearch;
            InstitutionComboBox.SelectedIndex = 0;
            InstitutionComboBox.SelectionChanged += ComboBox_SelectionChanged;

            //申请人员Combox
            SalesComboBox.SelectionChanged -= ComboBox_SelectionChanged;
            ObservableCollection<Sys_User> userList = new ObservableCollection<Sys_User>();
            Sys_User user = new Sys_User();
            user.Name = ControlStrings.SearchBox_NoRestrictions;
            userList.Add(user);
            foreach (Sys_User ss in CommonDataModel.Instance.InvoicingUser)
            {
                userList.Add(ss);
            }
            SalesComboBox.ItemsSource = userList;
            SalesComboBox.SelectedIndex = 0;
            SalesComboBox.SelectionChanged += ComboBox_SelectionChanged;

            //状态信息Combox
            StatusComboBox.SelectionChanged -= ComboBox_SelectionChanged;
            ObservableCollection<Sys_Dictionary> projectList = new ObservableCollection<Sys_Dictionary>();
            Sys_Dictionary project = new Sys_Dictionary();
            project.Name = ControlStrings.SearchBox_NoRestrictions;
            projectList.Add(project);
            foreach (Sys_Dictionary sp in DictionaryModel.Instance.InvoiceState)
            {
                projectList.Add(sp);
            }
            StatusComboBox.ItemsSource = projectList;
            StatusComboBox.SelectedIndex = 0;
            StatusComboBox.SelectionChanged += ComboBox_SelectionChanged;

            //初始化时间
            BeginDate1.SelectedDate = DateTime.Parse(PageStrings.SearchFilter_BeginDate);
            BeginDate2.SelectedDate = DateTime.Parse(PageStrings.SearchFilter_EndDate);
        }
        void ComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (PevPageIndex > 0)
            {
                PevPageIndex = 0;
                HandleData(false);
            }
        }
        #endregion

        #region 页面事件响应
        //Toolbar点击按钮事件
        private void InvoiceToolbar_ToolbarAction(object sender, Lib.Helper.ToolbarEventArgs e)
        {
            if (e.ToolbarAction == Constants.ToolbarAction.Create)
            {
                //string strUri = string.Format("/Views/FinanceManagement/InvoiceInfoPage.xaml" + "?ID={0}&Name={1}&Path={2}&Open={3}&InvoiceID={4}", _moduleID, Title, _modulePath, _allowOpen, -1);
                //this.NavigationService.Navigate(new Uri((strUri), UriKind.Relative));
                InvoiceInfoWindow iiw = new InvoiceInfoWindow(_moduleID, Title, _modulePath, _allowOpen, -1, -1);
                iiw.Show();
            }
            else if (e.ToolbarAction == Constants.ToolbarAction.Refresh)
            {
                PevPageIndex = 0;
                HandleData(false);
            }
            else if (e.ToolbarAction == Constants.ToolbarAction.Search)
            {
                PevPageIndex = 0;
                HandleData(false);
            }
            else if (e.ToolbarAction == Constants.ToolbarAction.Delete)
            {
                if (InvoiceGrid.SelectedItem != null)
                {
                    spGetFina_InvoiceListByCondition_Result selectItem = InvoiceGrid.SelectedItem as spGetFina_InvoiceListByCondition_Result;
                    if (selectItem.Status == DataConfigModel.Instance.ProjectStatus["NotStart"].DatabaseValue)
                    {
                        MessageBoxResult result = MessageBox.Show(string.Format(PageStrings.FinanceInvoicePage_DeleteingList, selectItem.Title), OtherStrings.MessageBox_Title, MessageBoxButton.OKCancel);
                        //_invoiceContext
                        if (result == MessageBoxResult.OK)
                        {
                            //调用存储过程删除一个项目,如果成功删除，则从数据集合中移除该项目
                            //_invoiceContext.CanDeleteProcedure("Fina_Invoice", selectItem.InvoiceID);
                            _pdc.DeleteProcedure("Fina_Invoice", selectItem.InvoiceID, " and InvoiceID=" + selectItem.InvoiceID, lo =>
                            {
                                if (lo.IsComplete)
                                {
                                    if (lo.Value)
                                    {
                                        MessageBox.Show(PageStrings.FinanceInvoicePage_DeleteSuccess);
                                        HandleData(false);
                                    }
                                    else
                                    {
                                        MessageBox.Show(PageStrings.FinanceInvoicePage_DeleteingWaring);
                                    }
                                }
                            }, null);
                        }
                    }
                    else
                    {
                        MessageBox.Show(string.Format(PageStrings.FinanceInvoicePage_DeleteingWaring));
                    }
                }
            }
        }

        //超链接数据点击事件
        private void InvocieHyperLink_Click(object sender, RoutedEventArgs e)
        {
            //string strUri = string.Format("/Views/FinanceManagement/InvoiceInfoPage.xaml" + "?ID={0}&Name={1}&Path={2}&Open={3}&InvoiceID={4}&ContractID={5}", _moduleID, Title, _modulePath, _allowOpen, (sender as HyperlinkButton).Tag.ToString(), (InvoiceGrid.SelectedItem as Fina_Invoice).ContractID);
            //this.NavigationService.Navigate(new Uri((strUri), UriKind.Relative));
            InvoiceInfoWindow iiw = new InvoiceInfoWindow(_moduleID, Title, _modulePath, _allowOpen, ((sender as HyperlinkButton).DataContext as spGetFina_InvoiceListByCondition_Result).InvoiceID, (int)(InvoiceGrid.SelectedItem as spGetFina_InvoiceListByCondition_Result).ContractID);
            iiw.Show();
        }
        #endregion

        #region 页面处理方法
        //加载分页控件
        private void DataPagerBindView(List<string> filters)
        {
            //查询该条件下所有数据量
            this._invoiceContext.GetInvoicePagerItemsCountByFilter(IsAllSelectData, WebContext.Current.User.UserID, filters, c =>
            {
                if (c.IsComplete)
                {
                    List<int> _pageTotalList = new List<int>();
                    for (int i = 0; i < c.Value; i++)
                    {
                        _pageTotalList.Add(i);
                    }
                    _pagerSource = new PagedCollectionView(_pageTotalList);
                    InvoiceDataPager.Source = _pagerSource;
                    DataAccountText.Text = string.Format(OtherStrings.ListAccountString, _pageTotalList.Count);
                }
            }, null);
        }
        //处理基本信息
        private void InvoiceListQuery_Completed(object sender, EventArgs e)
        {
            PevPageIndex = 1;//标示触发页码改变事件执行条件
            this.ContractComboBox.SelectionChanged -= ComboBox_SelectionChanged;
            this.CustomerComboBox.SelectionChanged -= ComboBox_SelectionChanged;
            try{
                InvokeOperation<List<spGetFina_InvoiceListByCondition_Result>> result = (InvokeOperation<List<spGetFina_InvoiceListByCondition_Result>>)sender;
                if (result.HasError)
                {
                    ErrorWindow.CreateNew(result.Error.InnerException);
                }
                else if (result.IsComplete)
                {
                    List<spGetFina_InvoiceListByCondition_Result> tempcos = result.Value;
                    InvoiceCollection.Clear();
                    foreach (spGetFina_InvoiceListByCondition_Result tempco in tempcos)
                    {
                        InvoiceCollection.Add(tempco);
                    }
                    InvoiceGrid.ItemsSource = InvoiceCollection;
                    this.ContractComboBox.SelectionChanged += ComboBox_SelectionChanged;
                    this.CustomerComboBox.SelectionChanged += ComboBox_SelectionChanged;
                }
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.InnerException);
            }
        }

        // 对基本信息进行处理
        private void SearchContract(int pageCurrent,List<string> filters)
        {
            //查询绑定的数据
            if (pageCurrent == -1)
            {
                pageCurrent = 0;
            }
            var load = _invoiceContext.GetFina_InvoiceListByCondition(WebContext.Current.User.UserID, IsAllSelectData, true, PageSize, pageCurrent + 1, filters);
            load.Completed += new EventHandler(InvoiceListQuery_Completed);
        }
        private List<string> GetFilters()
        {
            List<string> filters = new List<string>();
            filters.Clear();
            if (InstitutionComboBox.SelectedItem != null && byte.Parse(InstitutionComboBox.SelectedValue.ToString()) != 0)
            {
                byte institutionID = InstitutionComboBox.SelectedItem == null ? (byte)0 : byte.Parse(InstitutionComboBox.SelectedValue.ToString());
                filters.Add("InstitutionID:" + institutionID);
            }
            if (CustomerComboBox.SelectedItem != null && CustomerComboBox.SelectedValue != null && Int16.Parse(CustomerComboBox.SelectedValue.ToString()) != 0)
            {
                Int16 customerID = CustomerComboBox.SelectedItem == null ? (Int16)0 : Int16.Parse(CustomerComboBox.SelectedValue.ToString());
                filters.Add("CustomerID:" + customerID);
            }
            if (StatusComboBox.SelectedItem != null && Int16.Parse(StatusComboBox.SelectedValue.ToString()) != 0)
            {
                Int16 statusID = StatusComboBox.SelectedItem == null ? (Int16)0 : Int16.Parse(StatusComboBox.SelectedValue.ToString());
                filters.Add("Status:" + statusID);
            }
            if (!string.IsNullOrWhiteSpace(InvoiceSearchToolbar.SearchText.Text.Trim()) && !string.IsNullOrEmpty(InvoiceSearchToolbar.SearchText.Text.Trim()))
            {
                string title = InvoiceSearchToolbar.SearchText.Text.Trim();
                filters.Add("Title:" + title);
            }
            if (SalesComboBox.SelectedItem != null && int.Parse(SalesComboBox.SelectedValue.ToString()) != 0)
            {
                int createUserID = SalesComboBox.SelectedItem == null ? (int)0 : int.Parse(SalesComboBox.SelectedValue.ToString());
                filters.Add("InvoicingUser:" + createUserID);
            }
            if (ContractComboBox.SelectedItem != null && ContractComboBox.SelectedValue!=null && int.Parse(ContractComboBox.SelectedValue.ToString()) != 0)
            {
                int contractID = ContractComboBox.SelectedItem == null ? (int)0 : int.Parse(ContractComboBox.SelectedValue.ToString());
                filters.Add("ContractID:" + contractID);
            }
            Lib.Converters.DateConverter cv = new Lib.Converters.DateConverter();
            DateTime beginDate1 = (DateTime)BeginDate1.SelectedDate;
            DateTime beginDate2 = (DateTime)BeginDate2.SelectedDate;
            filters.Add("InvoiceDate|DateArea:" + cv.ConvertDBTime(beginDate1) + "," + cv.ConvertDBTime(beginDate2));
            return filters;
        }
        //处理筛选条件
        private void HandleData(bool isPagerChanged)
        {
            List<string> filters = GetFilters();
            if (!isPagerChanged)
            {
                DataPagerBindView(filters);
            }
            SearchContract(InvoiceDataPager.PageIndex, filters);
        }
        private void InvoiceDataPager_PageIndexChanged(object sender, EventArgs e)
        {
            if (PevPageIndex > 0)
            {
                HandleData(true);
            }
        }
        #endregion

        
    }
}
