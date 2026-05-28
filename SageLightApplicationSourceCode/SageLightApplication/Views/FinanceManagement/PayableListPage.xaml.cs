using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Navigation;
using SageLightApplication.Web.Models;
using SageLightApplication.Web.Services;
using System.Windows.Data;
using System.Collections.ObjectModel;
using SageLightApplication.Models;
using SageLightApplication.Controls;
using SageLightApplication.Lib.Helper;
using SageLightApplication.Lib.Definitions;
using SageLightApplication.Helpers;
using System.ServiceModel.DomainServices.Client;
using SageLightApplication.Assets.Resources;
using SageLightApplication.Windows;
using System.Text;
using System.Windows.Markup;
using System.Windows.Input;
using SageLightApplication.Lib.PopupMenu;

namespace SageLightApplication.Views.FinanceManagement
{
    public partial class PayableListPage : Page
    {
        #region 属性定义
        private SearchFilter sf = new SearchFilter();
        private string _moduleID = string.Empty;
        private string _modulePath = string.Empty;
        private bool _allowOpen = false;
        DataGrid dataGrid;
        private int PevPageIndex = 0;
        public int PageSize
        {
            get
            {
                return int.Parse(PageStrings.SageLightPager_Size);
            }
        }

        private int _realID;

        public int RealID
        {
            get { return _realID; }
            set { _realID = value; }
        }
        private FinanceDomainContext _financeContext = new FinanceDomainContext();
        private CustomerDomainContext _cdc = new CustomerDomainContext();
        //应付信息
        public ObservableCollection<spGetFinancePayableByCondition_Result> _payableList =
            new ObservableCollection<spGetFinancePayableByCondition_Result>();
        public ObservableCollection<Fina_HasPayable> _haspaybleList = new ObservableCollection<Fina_HasPayable>();
        //结算HyperLink集合
        List<HyperlinkButton> _hyperlinkButtonList = new List<HyperlinkButton>();
        private ObservableCollection<spGetFina_RealPayableByCondition_Result> _payableCollection = new ObservableCollection<spGetFina_RealPayableByCondition_Result>();

        public ObservableCollection<spGetFina_RealPayableByCondition_Result> PayableCollection
        {
            get { return _payableCollection; }
            set { _payableCollection = value; }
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
        private int projectID;

        public int ProjectID
        {
            get { return projectID; }
            set { projectID = value; }
        }
        private bool _isSupperUser;
        public bool IsSupperUser
        {
            get { return _isSupperUser; }
            set { _isSupperUser = value; }
        }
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

        #region 功能方法
       //查询应付信息
        private void SearchPayable(int pageCurrent, List<string> filters)
        {
            this.InstitutionComboBox.SelectionChanged -= ComboBox_SelectionChanged;
            this.AccountCombox.SelectionChanged -= ComboBox_SelectionChanged;
            //查询绑定的数据
            if (pageCurrent == -1)
            {
                pageCurrent = 0;
            }
            _financeContext.GetFina_RealPayableByCondition(WebContext.Current.User.UserID, IsAllSelectData, true,PageSize, pageCurrent + 1, filters, lo =>
            {
                if (lo.IsComplete)
                {
                    PevPageIndex = 1;
                    try
                    {
                        this._payableCollection.Clear();
                        foreach (spGetFina_RealPayableByCondition_Result r in lo.Value)
                        {
                            _payableCollection.Add(r);
                        }
                        PayableGrid.ItemsSource = _payableCollection;
                        this.InstitutionComboBox.SelectionChanged += ComboBox_SelectionChanged;
                        this.AccountCombox.SelectionChanged += ComboBox_SelectionChanged;
                    }
                    catch (Exception ex)
                    {
                        ErrorWindow.CreateNew(ex.Message);
                    }
                    myBusyIndicator.IsBusy = false;
                }
            }, null);
        }
        SystemDomainContext _sdc = new SystemDomainContext();
        void ComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            ComboBox cmb = sender as ComboBox;
            if (cmb.Name == "InstitutionComboBox")
            {
                if (InstitutionComboBox.SelectedValue != null)
                {
                    int InstitusID = int.Parse(InstitutionComboBox.SelectedValue.ToString());
                    LoadAccount(InstitusID);
                }
            }
            if (PevPageIndex > 0)
            {
                PevPageIndex = 0;
                HandleData(false);
            }
        }
        private List<string> GetFilters()
        {
            List<string> filters = new List<string>();
            filters.Clear();
            string name = PayableSearchToolbar.SearchText.Text.Trim();
            if (!string.IsNullOrEmpty(name))
            {
                filters.Add("Title:" + name);
            }
            string Number = NumberText.Text.Trim();
            if (!string.IsNullOrEmpty(Number))
            {
                filters.Add("SerialNumber:" + Number);
            }
            if (InstitutionComboBox.SelectedItem != null && Int16.Parse(InstitutionComboBox.SelectedValue.ToString()) != 0)
            {
                Int16 institutionID = InstitutionComboBox.SelectedItem == null ? (Int16)0 : Int16.Parse(InstitutionComboBox.SelectedValue.ToString());
                filters.Add("InstitutionID:" + institutionID);
            }
            if (AccountCombox.SelectedItem != null && Int16.Parse(AccountCombox.SelectedValue.ToString()) != 0)
            {
                int accoutnID = AccountCombox.SelectedItem == null ? (int)0 : int.Parse(AccountCombox.SelectedValue.ToString());
                filters.Add("AccountID:" + accoutnID);
            }
            List<SearchConditions> conditions = new List<SearchConditions>();
            if (_scs != null)
            {
                conditions.AddRange(_scs);
            }
            //foreach (SearchConditions tempr in conditions)
            //{
            //    switch (tempr.Name)
            //    {
            //        case "Annual":
            //            filters.Add(sf.FilterCombination("CreateTime|Annual:", tempr.Conditions));
            //            break;
            //        case "DateFilter":
            //            filters.Add(sf.FilterCombination("CreateTime|DateFilter:", tempr.Conditions));
            //            break;
            //    }
            //}
            Lib.Converters.DateConverter cv = new Lib.Converters.DateConverter();
            DateTime beginDate1;
            DateTime beginDate2;
            if (BeginDate1.SelectedDate != null)
            {
                beginDate1 = (DateTime)BeginDate1.SelectedDate;
            }
            else
            {
                beginDate1 = DateTime.Parse(PageStrings.SearchFilter_BeginDate);

            }
            if (BeginDate2.SelectedDate != null)
            {
                beginDate2 = (DateTime)BeginDate2.SelectedDate;
            }
            else
            {
                beginDate2 = DateTime.Parse(PageStrings.SearchFilter_EndDate);
            }
            filters.Add("PayableTime|DateArea:" + cv.ConvertDBTime(beginDate1) + "," + cv.ConvertDBTime(beginDate2));
            return filters;
        }
        //处理筛选条件
        private void HandleData(bool isPagerChanged)
        {
            List<string> filters = GetFilters();
            if (!isPagerChanged)
            {
                DataPagerBindView(filters);
                LoadSumData(filters);
            }
            SearchPayable(FinanceDataPager.PageIndex, filters);
        }
        private void LoadSumData(List<string> filters)
        {
            _financeContext.GetSumDataByFilter("realpay", WebContext.Current.User.UserID, IsAllSelectData, filters, string.Empty, lo =>
            {
                if (lo.IsComplete)
                {
                    GetSumData_Result result = lo.Value;
                    if (result != null)
                    {
                        RealAmountText.Text = (result.AccountReceiveable ?? 0).ToString("0.00");//实收合计
                    }
                }
            }, null);
        }
        private void DataPagerBindView(List<string> filters)
        {
            this.FinanceDataPager.PageIndexChanged -= FinanceDataPager_PageIndexChanged;
            //查询该条件下所有数据量
            this._financeContext.GetPagerItemsCountByFilter(IsAllSelectData, WebContext.Current.User.UserID, filters, "Fina_RealPayable", "RealPayableID", c =>
            {
                if (c.IsComplete)
                {
                    List<int> _pageTotalList = new List<int>();
                    for (int i = 0; i < c.Value; i++)
                    {
                        _pageTotalList.Add(i);
                    }
                    _pagerSource = new PagedCollectionView(_pageTotalList);
                    FinanceDataPager.Source = _pagerSource;
                    DataAccountText.Text = string.Format(OtherStrings.ListAccountString, _pageTotalList.Count);
                    this.FinanceDataPager.PageIndexChanged += FinanceDataPager_PageIndexChanged;
                }
            }, null);
        }

        void FinanceDataPager_PageIndexChanged(object sender, EventArgs e)
        {
            if (PevPageIndex > 0)
            {
                HandleData(true);
            }
        }
        //初始化Combox
        private void InitComboxData()
        {
            //机构Combox
            InstitutionComboBox.ItemsSource = CommonDataModel.Instance.InstitutionForSearch;
            InstitutionComboBox.SelectedIndex = 0;

            //初始化时间
            BeginDate1.SelectedDate = DateTime.Parse(PageStrings.SearchFilter_BeginDate);
            BeginDate2.SelectedDate = DateTime.Parse(PageStrings.SearchFilter_EndDate);
            LoadAccount(0);
            SetToolbar();
        }
        void LoadAccount(int institusID)
        {
            AccountCombox.Items.Clear();
            _sdc.GetAccountByOrgID(institusID, lo =>
            {
                if (lo.IsComplete)
                {
                    spGetAccountByOrgID_Result first = new spGetAccountByOrgID_Result();
                    first.AccountID = 0;
                    first.AccountInfo = ControlStrings.SearchBox_NoRestrictions;
                    AccountCombox.Items.Add(first);
                    foreach (spGetAccountByOrgID_Result r in lo.Value)
                    {
                        AccountCombox.Items.Add(r);
                    }
                    AccountCombox.SelectedIndex = 0;
                }
            }, null);
        }
        List<SearchConditions> SearchList = new List<SearchConditions>();
        List<SearchConditions> _scs = new List<SearchConditions>();
        // 初始化查询条件
        private void InitSearchCondition() 
        {
            PayableInfoSearch.SelectionChanged -= PayableInfoSearch_SelectionChanged;
            //查询分类
            SearchConditions tempType;
            //查询集合
            //查询条件
            SearchCondition tempCondition;
            #region 加载“时间筛选”选项
            tempType = new SearchConditions();
            tempType.Title = PageStrings.FinancePage_DateFilter;
            tempType.Name = "DateFilter";
            tempType.CanSelectMultipleItems = false;
            SearchList.Add(tempType);
            
            tempCondition = new SearchCondition();
            tempCondition.Value = PageStrings.FinancePage_ConditionNow;
            tempType.Conditions.Add(tempCondition);
            tempCondition = new SearchCondition();
            tempCondition.Value = PageStrings.FinancePage_ConditionWeek;
            tempType.Conditions.Add(tempCondition);
            tempCondition = new SearchCondition();
            tempCondition.Value = PageStrings.FinancePage_ConditionMonth;
            tempType.Conditions.Add(tempCondition);
            tempCondition = new SearchCondition();
            tempCondition.Value = PageStrings.FinancePage_ConditionThreeMonths;
            tempType.Conditions.Add(tempCondition);
            tempCondition = new SearchCondition();
            tempCondition.Value = PageStrings.FinancePage_ConditionYear;
            tempType.Conditions.Add(tempCondition);
            PayableInfoSearch.Conditions = SearchList;
            PayableInfoSearch.SelectionChanged+=PayableInfoSearch_SelectionChanged;
            #endregion
        }
        #endregion

        #region 初始化，数据加载
        public PayableListPage()
        {
            InitializeComponent();
            _isSupperUser = WebContext.Current.User.isSupperUser;
            _isBalanceUser = WebContext.Current.User.isBalanceUser;
            PayableToolbar.ToolbarAction += new Toolbar.ToolbarClick(PayableToolbar_ToolbarAction);
            FinanceDataPager.PageSize = this.PageSize;
            HandleData(false);
        }

        //结算超链接加载
        private void BalanceButton_Loaded(object sender, RoutedEventArgs e)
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
        private void PayableToolbar_ToolbarAction(object sender, ToolbarEventArgs e)
        {
            if (e.ToolbarAction == Constants.ToolbarAction.Create)
            {
                ShowWindow("create");
            }
            else if (e.ToolbarAction == Constants.ToolbarAction.Modify)
            {
                ShowWindow("edit");
            }
            else if (e.ToolbarAction == Constants.ToolbarAction.Refresh)
            {
                if (PevPageIndex > 0)
                {
                    PevPageIndex = 0;
                    HandleData(false);
                }
            }
        }
        //页面加载
        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
             InitComboxData();
             //InitSearchCondition();
        }
        #endregion
       
        #region 事件处理
        //结算点击事件
        private void BalanceButton_Click(object sender, RoutedEventArgs e)
        {
            SettleAccountsWindow settleWindow = new SettleAccountsWindow(this.PayableGrid.SelectedItem as spGetFinancePayableByCondition_Result,null);
            settleWindow.Closing += new EventHandler<System.ComponentModel.CancelEventArgs>(settleWindow_Closing);
            settleWindow.Show();
        }

        void settleWindow_Closing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (PevPageIndex > 0)
            {
                PevPageIndex = 0;
                HandleData(false);
            }
        }
        private void PayableInfoSearch_SelectionChanged(object sender, SearchConditionsEventArgs e)
        {
            List<SearchConditions> tempscsr = e.SearchConditions;
            if (tempscsr != null)
            {
                if (tempscsr.Count >= 1)
                {
                    _scs = tempscsr;
                }
                else
                {
                    _scs = null;
                }
            }
            else
            {
                _scs = null;
            }
            if (PevPageIndex > 0)
            {
                PevPageIndex = 0;
                HandleData(false);
            }
        }

        private void PayableGrid_LoadingRowDetails(object sender, DataGridRowDetailsEventArgs e)
        {
            spGetFina_RealPayableByCondition_Result RealPayable = e.Row.DataContext as spGetFina_RealPayableByCondition_Result;
            if (RealPayable != null)
            {
                this._financeContext.GetFina_HasPayableConditionByRealID(RealPayable.RealPayableID, lo =>
                {
                    if (lo.IsComplete && lo.Value != null)
                    {
                        ObservableCollection<spGetFina_HasPayableByRealID_Result> hasPayableList = new ObservableCollection<spGetFina_HasPayableByRealID_Result>();
                        foreach (spGetFina_HasPayableByRealID_Result result in lo.Value)
                        {
                            hasPayableList.Add(result);
                        } 
                        ((e.DetailsElement as TabControl).SelectedContent as DataGrid).ItemsSource = hasPayableList;
                    }
                }, null);
            }
            PayableToolbar.ModifyButton.IsEnabled = true;
        }

        // 当用户导航到此页面时执行。
        protected override void OnNavigatedTo(NavigationEventArgs e)
        {string s=this.NavigationContext.ToString();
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

       //查询
        private void PayableSearchToolbar_ToolbarAction(object sender, ToolbarEventArgs e)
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
        #endregion
       
        #region 设置控件状态
        private void SetToolbar()
        {
            //隐藏操作按钮
            PayableToolbar.CollapsedAllButton();
            PayableToolbar.RefreshButton.Visibility = Visibility.Visible;
            bool[] _userPermissions = GetUserPermission.GetModulePermission(_moduleID);
            if (_userPermissions[1])
            {
                //无新增权限
                PayableToolbar.CreateButton.Visibility = Visibility.Visible;
            }
            if (_userPermissions[3])
            {
                //无删除权限
               // PayableToolbar.DeleteButton.Visibility = Visibility.Visible;
            }
            PayableSearchToolbar.SearchButton.Visibility = Visibility.Visible;
            PayableToolbar.RefreshButton.Visibility = Visibility.Visible;
            PayableToolbar.ModifyButton.Visibility = System.Windows.Visibility.Visible;
            PayableToolbar.ModifyButton.IsEnabled = false;
        }
        #endregion            
        void ImgShare_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            spGetFina_RealPayableByCondition_Result selectItem = PayableGrid.SelectedItem as spGetFina_RealPayableByCondition_Result;
            if (selectItem != null)
            {
                Windows.ShareWindow window = new Windows.ShareWindow(selectItem.RealPayableID, Windows.ShareTable.RealPayable);
                window.Show();
            }
        }
        void Menu_ModifyItem(object sender, MouseButtonEventArgs e)
        {
            ShowWindow("edit");
        }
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
                if (popupMenu.Items.Count > 0)
                {
                    popupMenu.TriggerLeftClick(sender, sender, e);
                }
            }
            else
            {
                spGetFina_RealPayableByCondition_Result selectItem = PayableGrid.SelectedItem as spGetFina_RealPayableByCondition_Result;
                if (selectItem != null)
                {
                    List<string> filters= new  List<string>();
                    string filter = "RealPayableID:" + selectItem.RealPayableID;
                    filters.Add(filter);
                    _financeContext.GetFina_RealPayableByCondition(WebContext.Current.User.UserID, false, false, 0, 0, filters, lo => {
                        if (lo.IsComplete)
                        {
                            List<spGetFina_RealPayableByCondition_Result> list = lo.Value;
                            spGetFina_RealPayableByCondition_Result sfrpbc = list.SingleOrDefault();
                            if (sfrpbc != null)
                            {
                                if (sfrpbc.CreateUserID == WebContext.Current.User.UserID)
                                {
                                    MenuSettings.AddItemToMenus(popupMenu, 0, "ShareItemMenu", "共享设置", false, ImgShare_MouseLeftButtonUp, "/Assets/Resources/Icons/MenuIcon/Increase.png");
                                    MenuSettings.AddItemToMenus(popupMenu, 1, "ModifyItemMenu", "修    改", false, Menu_ModifyItem, "/Assets/Resources/Icons/ActionIcon/edit.png");
                                }
                                else if (sfrpbc.EditorID.Contains(WebContext.Current.User.UserID.ToString()))
                                {
                                    MenuSettings.AddItemToMenus(popupMenu, 0, "ShareItemMenu", "共享设置", false, ImgShare_MouseLeftButtonUp, "/Assets/Resources/Icons/MenuIcon/Increase.png");
                                    MenuSettings.AddItemToMenus(popupMenu, 0, "ModifyItemMenu", "修    改", false, Menu_ModifyItem, "/Assets/Resources/Icons/ActionIcon/edit.png");
                                    if (popupMenu.Items.Count > 0)
                                    {
                                        popupMenu.TriggerLeftClick(sender, sender, e);
                                    }
                                }
                            }
                        }
                    }, null);
                }
            }
        }

        private void TitleHyperLink_Click(object sender, RoutedEventArgs e)
        {
            ShowWindow("view");
        }

        void ShowWindow(string type)
        {
            switch (type)
            {
                case "create":
                    PayableInfoWindow pwin = new PayableInfoWindow(_moduleID, "新建实付信息", _modulePath, _allowOpen, 0, true);
                    pwin.Title = "新建实付信息";
                    pwin.Show();
                    break;
                case "edit":
                    if (PayableGrid.SelectedItem != null)
                    {
                        spGetFina_RealPayableByCondition_Result item = PayableGrid.SelectedItem as spGetFina_RealPayableByCondition_Result;
                        pwin = new PayableInfoWindow(_moduleID, "实付信息：【" + item.Title + "】", _modulePath, _allowOpen, item.RealPayableID, true);
                        pwin.Title = "实付信息：【" + item.Title + "】";
                        pwin.Show();
                    }
                    else
                    {
                        MessageBox.Show("请选择一项实付信息");
                    }
                    break;
                case "view":
                    if (PayableGrid.SelectedItem != null)
                    {
                        spGetFina_RealPayableByCondition_Result item = PayableGrid.SelectedItem as spGetFina_RealPayableByCondition_Result;
                        pwin = new PayableInfoWindow(_moduleID, "实付信息：【" + item.Title + "】", _modulePath, _allowOpen, item.RealPayableID, false);
                        pwin.Title = "实付信息：【" + item.Title + "】";
                        pwin.Show();
                    }
                    else
                    {
                        MessageBox.Show("请选择一项实付信息");
                    }
                    break;
            }
        }
    }
}
