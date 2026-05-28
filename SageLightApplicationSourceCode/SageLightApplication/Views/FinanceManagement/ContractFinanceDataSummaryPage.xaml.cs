using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Net;
using System.ServiceModel.DomainServices.Client;
using System.Windows;
using System.Windows.Browser;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using SageLightApplication.Assets.Resources;
using SageLightApplication.Controls;
using SageLightApplication.Helpers;
using SageLightApplication.Lib.Definitions;
using SageLightApplication.Lib.Helper;
using SageLightApplication.Models;
using SageLightApplication.Web.Models;
using SageLightApplication.Web.Services;
using SageLightApplication.Windows;
using SageLightApplication.Views.CustomerManagement;
using System.ComponentModel;

namespace SageLightApplication.Views.FinanceManagement
{
    public partial class ContractFinanceDataSummaryPage : UserControl
    {
        #region 属性定义
        private SearchFilter sf = new SearchFilter();
        public string ModuleID = string.Empty;
        public string ModulePath = string.Empty;
        public bool AllowOpen = false;
        private FinanceDomainContext _financeContext = new FinanceDomainContext();
        private CustomerDomainContext _cdc = new CustomerDomainContext();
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

        private ObservableCollection<ContractFinance> _financeCollection = new ObservableCollection<ContractFinance>();
        /// <summary>
        /// DataGrid的源
        /// </summary>
        public ObservableCollection<ContractFinance> FinanceCollection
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
        public ContractFinanceDataSummaryPage()
        {
            InitializeComponent();
            _isSupperUser = WebContext.Current.User.isSupperUser;
            _isBalanceUser = WebContext.Current.User.isBalanceUser;
        }
        
        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            SGComboBoxBinding binding = new SGComboBoxBinding(ChannelComboBox, WindowSourceType.channel, true);
            binding.SetChannelComboBoxData();
            //SetChannelComboBoxContext();
            binding = new SGComboBoxBinding(CustomerCombox, WindowSourceType.customer, true);
            binding.SetCustomerComboBoxData();
            //基本信息绑定  
            FinanceDataPager.PageSize = PageSize;
            //人员绑定
            SalesComboBox.ItemsSource = CommonDataModel.Instance.SalesUserForSearch;
            HandleData(false);
            InitSearchCondition();
            FinanceToolbar.CollapsedAllButton();
            FinanceToolbar.RefreshButton.Visibility = Visibility.Visible;
            FinanceToolbar.ExportButton.Visibility = Visibility.Visible;
        }
        
        List<SearchConditions> SearchList = new List<SearchConditions>();
        List<SearchConditions> _scs = new List<SearchConditions>();
        // 初始化查询条件
        private void InitSearchCondition()
        {
            //查询分类
            SearchConditions tempType;
            //查询集合
            //查询条件
            SearchCondition tempCondition;
            #region 加载“是否结算”选项
            tempType = new SearchConditions();
            tempType.Title = PageStrings.FinancePage_ConditionTitle;
            tempType.Name = "BalanceAccounts";
            tempType.CanSelectMultipleItems = false;
            SearchList.Add(tempType);

            tempCondition = new SearchCondition();
            tempCondition.Value = PageStrings.FinancePage_ConditionYes;
            tempType.Conditions.Add(tempCondition);

            tempCondition = new SearchCondition();
            tempCondition.Value = PageStrings.FinancePage_ConditionNo;
            tempType.Conditions.Add(tempCondition);
            #endregion
            #region  加载“汇款选项”选项
            tempType = new SearchConditions();
            tempType.Title = PageStrings.FinancePage_ConditionRecieve;
            tempType.Name = "ReceivedPayments";
            tempType.CanSelectMultipleItems = false;
            SearchList.Add(tempType);

            tempCondition = new SearchCondition();
            tempCondition.Value = PageStrings.FinancePage_ConditionHasRecieve;
            tempType.Conditions.Add(tempCondition);

            tempCondition = new SearchCondition();
            tempCondition.Value = PageStrings.FinancePage_ConditionNoRecieve;
            tempType.Conditions.Add(tempCondition);

            tempCondition = new SearchCondition();
            tempCondition.Value = PageStrings.FinancePage_ConditionRecieveComplete;
            tempType.Conditions.Add(tempCondition);
            #endregion
            #region 加载“年度筛选”选项
            this._financeContext.GetFinanceAnnuals(c => {
                if (c.IsComplete)
                {
                    if (c.Value.Count > 0)
                    {
                        tempType = new SearchConditions();
                        tempType.Title = PageStrings.FinancePage_ConditionAnnualOption;
                        tempType.Name = "Annual";
                        tempType.CanSelectMultipleItems = true;
                        SearchList.Add(tempType);
                        foreach (spGetTable_Annuals_Result sar in c.Value)
                        {
                            if (sar.Annual != null)
                            {
                                tempCondition = new SearchCondition();
                                tempCondition.Value = sar.Annual;
                                tempType.Conditions.Add(tempCondition);
                            }
                        }
                    }
                    //当年度加载完成之后，填充左右选项到SearchBox
                    SummaryInfoSearch.Conditions = SearchList;
                }
            },null);
            #endregion
        }
        #endregion
        #region 事件执行
        //付款结算事件
        private void PayableBalanceButton_Click(object sender, RoutedEventArgs e)
        {
            ContractFinance tempResult = this.FinanceGrid.SelectedItem as ContractFinance;

            spGetFinancePayableByCondition_Result temp = new spGetFinancePayableByCondition_Result();
            temp.ContractID = Convert.ToInt32(tempResult.ContractID);
            temp.Name = tempResult.Name;
            temp.HasPayableAmount = tempResult.HasPayable;
            temp.NotPaying = tempResult.NotPayable;
            temp.PayableAmount = tempResult.Payable;
            SettleAccountsWindow settleWindow = new SettleAccountsWindow(temp, null);
            settleWindow.Closing += new EventHandler<System.ComponentModel.CancelEventArgs>(settleWindow_Closing);
            settleWindow.Show();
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
            ContractFinance tempResult = this.FinanceGrid.SelectedItem as ContractFinance;
            spGetFina_RealCollection_Result temp = new spGetFina_RealCollection_Result();
            temp.ContractID = Convert.ToInt32(tempResult.ContractID);
            temp.Name = tempResult.Name;
            temp.HasReceivedAmount = tempResult.HasAmount;
            temp.NotPaying = tempResult.NotHasAmount;
            temp.ReceivedBalanceAmount = tempResult.RecivedBalanceAmount;
            SettleAccountsWindow settleWindow = new SettleAccountsWindow(null, temp);
            settleWindow.Closing += new EventHandler<System.ComponentModel.CancelEventArgs>(settleWindow_Closing);
            settleWindow.Show();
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
                if (hplBtn.Tag != null)
                {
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
        }
        private void FinanceToolbar_ToolbarAction(object sender, ToolbarEventArgs e)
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
                string[] SumArray = GetSumFilter().Split('&');
                _financeContext.ExportFinanceExcelFile(WebContext.Current.User.UserID,
                    IsAllSelectData, GetFilters(), SumArray[0], SumArray[1],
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
                int? CID = ((e.DetailsElement as TabControl).DataContext as ContractFinance).ContractID;
                //已付详细信息
                LoadOperation<spGetContactPayableInfoByCondition_Result> lo = _financeContext.Load(this._financeContext.GetContractProjectPayInfoByConditionQuery((int)CID));
                lo.Completed += (s, ev) =>
                {
                    IEnumerator<spGetContactPayableInfoByCondition_Result> ie = lo.Entities.GetEnumerator();
                    if (lo.Entities.Count() > 0)
                    {
                        ObservableCollection<spGetContactPayableInfoByCondition_Result> RealPayableList = new ObservableCollection<spGetContactPayableInfoByCondition_Result>();
                        while (ie.MoveNext())
                        {
                            RealPayableList.Add(ie.Current);
                        }
                        (((e.DetailsElement as TabControl).Items[1] as TabItem).Content as DataGrid).ItemsSource  = RealPayableList;
                    }
                };
                //已收详细信息
                LoadOperation<spGetHasRevicedListByCondition_Result> lor = this._financeContext.Load(this._financeContext.GetProjectAmountByContractIDQuery((int)CID)); ;
                lor.Completed += (s, ev) =>
                {
                    IEnumerator<spGetHasRevicedListByCondition_Result> ie = lor.Entities.GetEnumerator();
                    if (lo.Entities.Count() > 0)
                    {
                        ObservableCollection<spGetHasRevicedListByCondition_Result> _realCollectionList = new ObservableCollection<spGetHasRevicedListByCondition_Result>();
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
            int contractID = 0;
            contractID = Convert.ToInt32((FinanceGrid.SelectedItem as ContractFinance).ContractID);
            LoadOperation<Fina_HasPayable> lo = _financeContext.Load(this._financeContext.GetFina_HasPayableByContractIDQuery(contractID));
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

        //SearchBox控件选择
        private void SummarySearchBox_SelectionChanged(object sender, SearchConditionsEventArgs e)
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
            } if (PevPageIndex > 0)
            {
                PevPageIndex = 0;
                HandleData(false);
            }
        }
        #endregion

        #region 功能方法
        //查询合同信息
        private void SearchContract(int pageCurrent, List<string> filters,string sumfilter)
        {
            //查询绑定的数据
            if (pageCurrent == -1)
            {
                pageCurrent = 0;
            }
            string[] SumArray = sumfilter.Split('&');
            var load = _financeContext.Load(_financeContext.GetFinanceListByConditionQuery(WebContext.Current.User.UserID, IsAllSelectData, true, PageSize, pageCurrent + 1, filters, SumArray[0], SumArray[1]));
            load.Completed += new EventHandler(load_Completed);
        }

        void load_Completed(object sender, EventArgs e)
        {
            this.ChannelComboBox.SelectionChanged -= ComboBox_SelectionChanged;
            this.SalesComboBox.SelectionChanged -= ComboBox_SelectionChanged;
            this.CustomerCombox.SelectionChanged -= ComboBox_SelectionChanged;
            PevPageIndex = 1;
            try
            {
                LoadOperation<spGetFinanceListByCondition_Result> result = (LoadOperation<spGetFinanceListByCondition_Result>)sender;
                this._financeCollection.Clear();
                IEnumerator<spGetFinanceListByCondition_Result> ie = result.Entities.GetEnumerator();
                while (ie.MoveNext())
                {
                    this._financeCollection.Add( ConvertContractFinance(ie.Current));
                }
                FinanceGrid.ItemsSource = FinanceCollection;
                this.ChannelComboBox.SelectionChanged += ComboBox_SelectionChanged;
                this.SalesComboBox.SelectionChanged += ComboBox_SelectionChanged;
                this.CustomerCombox.SelectionChanged += ComboBox_SelectionChanged;
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.Message);
            }
            myBusyIndicator.IsBusy = false;
        }
        void ComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (PevPageIndex > 0 )
            {
                PevPageIndex = 0;
                HandleData(false);
            }
        }
        private List<string> GetFilters()
        {
            List<string> filters = new List<string>();
            filters.Clear();
            string name = FinanceSearchToolbar.SearchText.Text.Trim();
            if (!string.IsNullOrEmpty(name))
            {
                filters.Add("Name:" + name);
            }
            if (CustomerCombox.SelectedItem != null && Int16.Parse(CustomerCombox.SelectedValue.ToString()) != 0)
            {
                int customerID = CustomerCombox.SelectedItem == null ? (int)0 : int.Parse(CustomerCombox.SelectedValue.ToString());
                filters.Add("Customers:" + customerID);
            }
            if (ChannelComboBox.SelectedItem != null && ChannelComboBox.SelectedValue!=null && Int16.Parse(ChannelComboBox.SelectedValue.ToString()) != 0)
            {
                int channelID = ChannelComboBox.SelectedItem == null ? (int)0 : int.Parse(ChannelComboBox.SelectedValue.ToString());
                filters.Add("ChannelID:" + channelID);
            }
            if (SalesComboBox.SelectedItem != null && Int16.Parse(SalesComboBox.SelectedValue.ToString()) != 0)
            {
                int saleUser = SalesComboBox.SelectedItem == null ? (int)0 : int.Parse(SalesComboBox.SelectedValue.ToString());
                filters.Add("SalesUserID:" + saleUser);
            }
            List<SearchConditions> conditions = new List<SearchConditions>();
            if (_scs != null)
            {
                conditions.AddRange(_scs);
            }
            foreach (SearchConditions tempr in conditions)
            {
                switch (tempr.Name)
                {
                    case "Annual":
                        filters.Add(sf.FilterCombination("Annual|Annual:", tempr.Conditions));
                        break;
                }
            }
            return filters;
        }
        public string GetSumFilter()
        {
            List<SearchConditions> conditions = new List<SearchConditions>();
            if (_scs != null)
            {
                conditions.AddRange(_scs);
            }
            string sumfilter = " HAVING 1=1 ";
            string sumfilter1 = " HAVING 1=1 ";
            foreach (SearchConditions tempr in conditions)
            {
                switch (tempr.Name)
                {
                    case "BalanceAccounts":
                        foreach (SearchCondition temp in tempr.Conditions)
                        {
                            if (temp.Value.ToString() == PageStrings.FinancePage_ConditionYes)
                            {
                                sumfilter += " and sum(c.BalanceAmount) >0 ";
                                sumfilter1 += " and sum(c1.BalanceAmount) > 0 ";
                            }
                            else if (temp.Value.ToString() == PageStrings.FinancePage_ConditionNo)
                            {
                                sumfilter += " and (sum(c.BalanceAmount) <=0 or sum(c.BalanceAmount) is null) ";
                                sumfilter1 += " and (sum(c1.BalanceAmount) <=0 or sum(c1.BalanceAmount) is null) ";
                            }
                        }
                        break;
                    case "ReceivedPayments":
                        foreach (SearchCondition temp in tempr.Conditions)
                        {
                            if (temp.Value.ToString() == PageStrings.FinancePage_ConditionHasRecieve)
                            {
                                sumfilter += " and ((sum(b.Amount) > sum(c.Amount) and sum(c.Amount)>0) or (sum(b.Amount) is null and sum(c.Amount)>0)) ";
                                sumfilter1 += " and ((sum(b1.Amount) > sum(c1.Amount) and sum(c1.Amount)>0) or (sum(b1.Amount) is null and sum(c1.Amount)>0)) ";
                            }
                            else if (temp.Value.ToString() == PageStrings.FinancePage_ConditionNoRecieve)
                            {
                                sumfilter += " and (sum(c.Amount) = 0 or  sum(c.Amount) is null) ";
                                sumfilter1 += " and (sum(c1.Amount) = 0 or  sum(c1.Amount) is null) ";
                            }
                            else if (temp.Value.ToString() == PageStrings.FinancePage_ConditionRecieveComplete)
                            {
                                sumfilter += " and sum(b.Amount) - sum(c.Amount) = 0 ";
                                sumfilter1 += " and sum(b1.Amount) - sum(c1.Amount) = 0 ";
                            }
                        }
                        break;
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
            SearchContract(FinanceDataPager.PageIndex, filters, sumfilter);
        }

        private void LoadSumData(List<string> filters, string sumfilter)
        {
            string[] SumArray = sumfilter.Split('&');
            _financeContext.GetSumDataByFilter("contract", WebContext.Current.User.UserID, IsAllSelectData, filters, SumArray[0], lo =>
            {
                if (lo.IsComplete)
                {
                    GetSumData_Result result = lo.Value;
                    if (result != null)
                    {
                        ReceivedTextBlock.Text =(result.AccountReceiveable??0).ToString("0.00");//应收
                        HasReceivedTextBlock.Text = (result.HasAmount ?? 0).ToString("0.00");//已收
                        NoHasReceivedTextBlock.Text = (result.NotHasAmount ?? 0).ToString("0.00");//未收
                        PayableTextBlock.Text = (result.Payable ?? 0).ToString("0.00");//应付
                        HasPayabledTextBlock.Text = (result.HasPayable ?? 0).ToString("0.00");//已付
                        NoHasPayabledTextBlock.Text = (result.NotPayable ?? 0).ToString("0.00");//未付
                        ProfitTextBlock.Text = (result.Profit ?? 0).ToString("0.00");//利润
                        InvoiceTextBlock.Text = (result.InvoiceAmount ?? 0).ToString("0.00");//发票
                    }
                }
            }, null);
        }

        private void DataPagerBindView(List<string> filters)
        {
            //绑定DataPager控件时注销页码改变事件
            this.FinanceDataPager.PageIndexChanged -= FinanceDataPager_PageIndexChanged;
            //查询该条件下所有数据量
            this._financeContext.GetPagerItemsCountByFilter(IsAllSelectData, WebContext.Current.User.UserID, filters, "Contract_BaseInfo", "ContractID", c =>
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
                    //DataPager控件完成后，注册页码改变时间
                    DataAccountText.Text = string.Format(OtherStrings.ListAccountString, _pageTotalList.Count);
                    this.FinanceDataPager.PageIndexChanged += FinanceDataPager_PageIndexChanged;
                }
            }, null);
        }
        #endregion

        private void FinanceDataPager_PageIndexChanged(object sender, EventArgs e)
        {
            if (PevPageIndex > 0)
            {
                HandleData(true);
            }
        }
        private void checkSettlement_Checked(object sender, RoutedEventArgs e)
        {
            Button ck = (Button)sender;
            ContractFinance Finance = ((Button)sender).DataContext as ContractFinance;
            if (Finance != null)
            {
                var query = _cdc.Load(_cdc.GetContract_BaseInfoQuery().Where(it => it.ContractID == Finance.ContractID));
                query.Completed += (s, ev) =>
                {
                    if (query.IsComplete)
                    {
                        IEnumerator<Contract_BaseInfo> ie = query.Entities.GetEnumerator();
                        if (ie.MoveNext())
                        {
                            if (ie.Current != null)
                            {
                                Contract_BaseInfo cb = ie.Current;
                                MessageBoxResult result = MessageBox.Show(ie.Current.Name + ",是否改变结算状态？", "结算状态", MessageBoxButton.OKCancel);
                                foreach (ContractFinance cf in _financeCollection)
                                {
                                    if (cf.ContractID == Finance.ContractID)
                                    {
                                        if (result == MessageBoxResult.OK)
                                        {
                                            if (cb.IsSettlement ?? false)
                                            {
                                                cb.IsSettlement = false;
                                                //((Button)sender).Content = "没有";
                                                cf.IsSettlement = false;
                                            }
                                            else
                                            {
                                                cb.IsSettlement = true;
                                                //((Button)sender).Content = "有";
                                                cf.IsSettlement = true;
                                            }
                                            _cdc.SubmitChanges();
                                        }
                                        break;
                                    }
                                }
                            }
                        }
                    }
                };
            }
            //((CheckBox)sender).IsEnabled = false;
        }

        private void ContractHyperLink_Click(object sender, RoutedEventArgs e)
        {
            int conid = (FinanceGrid.SelectedItem as ContractFinance).ContractID;
            ContractWindow cw = new ContractWindow(DataConfigModel.Instance.ModuleIDByPage["ContractPage"], (FinanceGrid.SelectedItem as ContractFinance).Name, "/Customer/Contract", true, conid, 0, 0, string.Empty);
            cw.Show();
        }

        private ContractFinance ConvertContractFinance(spGetFinanceListByCondition_Result result)
        {
            ContractFinance cf = new ContractFinance();
            cf.ContractSettleID = result.ContractSettleID.ToString();
            cf.ContractID = result.ContractID;
            cf.HasAmount = result.HasAmount;
            cf.HasPayable = result.HasPayable;
            cf.InvoiceAmount = result.InvoiceAmount;
            cf.isHasPay = result.isHasPay;
            cf.isHasReciece = result.isHasReciece;
            cf.isPayBalance = result.isPayBalance;
            cf.isRecieceBalance = result.isRecieceBalance;
            cf.IsSettlement = result.IsSettlement;
            cf.Name = result.Name;
            cf.NotHasAmount = result.NotHasAmount;
            cf.NotPayable = result.HasPayable;
            cf.Payable = result.Payable;
            cf.PayableBalanceAmount = result.PayableBalanceAmount;
            cf.Profit = result.Profit;
            cf.RecivedBalanceAmount = result.RecivedBalanceAmount;
            cf.AccountReceiveable = result.AccountReceiveable;
            return cf;
        }
    }

    public class ContractFinance : INotifyPropertyChanged
    {
        public string ContractSettleID { get; set; }
        public string Name { get; set; }
        public int ContractID { get; set; }
        //public Nullable<bool> IsSettlement { get; set; }
        //public Nullable<decimal> AccountReceiveable { get; set; }
        public Nullable<decimal> HasAmount { get; set; }
        public Nullable<decimal> NotHasAmount { get; set; }
        public Nullable<decimal> RecivedBalanceAmount { get; set; }
        public Nullable<decimal> Payable { get; set; }
        public Nullable<decimal> HasPayable { get; set; }
        public Nullable<decimal> NotPayable { get; set; }
        public Nullable<decimal> PayableBalanceAmount { get; set; }
        public Nullable<decimal> InvoiceAmount { get; set; }
        public Nullable<decimal> Profit { get; set; }
        public Nullable<int> isRecieceBalance { get; set; }
        public Nullable<int> isHasReciece { get; set; }
        public Nullable<int> isPayBalance { get; set; }
        public Nullable<int> isHasPay { get; set; }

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

        private Nullable<bool> isSettlement;
        public Nullable<bool> IsSettlement
        {
            get { return isSettlement; }
            set
            {
                isSettlement = value;
                NotifyPropertyChanged("IsSettlement");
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
