using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.IO;
using System.Windows.Navigation;
using System.Windows.Data;
using System.Collections.ObjectModel;
using SageLightApplication.Web.Models;
using SageLightApplication.Web.Services;
using System.ServiceModel.DomainServices.Client;
using SageLightApplication.Models;
using SageLightApplication.Lib.Definitions;
using SageLightApplication.Assets.Resources;
using SageLightApplication.Windows;
using System.Collections;
using System.ComponentModel;

namespace SageLightApplication.Views.FinanceManagement
{
    public partial class InvoiceInfoPage : Page, INinanceControl, INotifyPropertyChanged
    {
        #region 属性
        public ObservableCollection<Fina_Invoice> _invoiceCollection =
            new ObservableCollection<Fina_Invoice>();
        public FlowDomainContext _flowContext = new FlowDomainContext();
        private PagedCollectionView _invoiceCollectionView;
        private FinanceDomainContext _fdc = new FinanceDomainContext();
        private string _moduleID = string.Empty;
        private string _modulePath = string.Empty;
        private bool _allowOpen = false;
        private bool _isNewInvoice = false;
        private FlowWindow _invoiceWindow;
        private AmountError _ammountError = new AmountError();
        private double _errorDataFormRHight;
        public InvoiceListPage ParentPage { get; set; }
        /// <summary>
        /// 发票列表信息
        /// </summary>
        public PagedCollectionView InvoiceCollectionView
        {
            get
            {
                if (_invoiceCollectionView == null)
                {
                    this._invoiceCollectionView = new PagedCollectionView(this._invoiceCollection);
                    this._invoiceCollectionView.PageSize = 20;
                }
                return _invoiceCollectionView;
            }
        }

        private int _invoiceID;

        public int InvoiceID
        {
            get { return _invoiceID; }
            set { _invoiceID = value; }
        }

        private int _contractID;

        public int ContractID
        {
            get { return _contractID; }
            set { _contractID = value; }
        }

        private decimal _receivableAmount;

        public decimal ReceivableAmount
        {
            get { return _receivableAmount; }
            set { _receivableAmount = value; }
        }

        private decimal _allReceivableAmount;

        public decimal AllReceivableAmount
        {
            get { return _allReceivableAmount; }
            set { _allReceivableAmount = value; }
        }

        private decimal _contractAllAmount;

        public decimal ContractAllAmount
        {
            get { return _contractAllAmount; }
            set { _contractAllAmount = value; }
        }

        private string _invoiceGUID;

        public string InvoiceGUID
        {
            get { return _invoiceGUID; }
            set { _invoiceGUID = value; }
        }

        private string _projectNumber;
        public string ProjectNumber
        {
            get { return _projectNumber; }
            set
            {
                _projectNumber = value;
                NotifyPropertyChanged("ProjectNumber");
            }
        }
        private string _projectName;
        public string ProjectName
        {
            get { return _projectName; }
            set
            {
                _projectName = value;
                NotifyPropertyChanged("ProjectName");
            }
        }

        private string _projectStatus;
        public string ProjectStatus
        {
            get { return _projectStatus; }
            set
            {
                _projectStatus = value;
                NotifyPropertyChanged("ProjectStatus");
            }
        }

        private string _projectGUID;
        public string ProjectGUID
        {
            get { return _projectGUID; }
            set
            {
                _projectGUID = value;
                NotifyPropertyChanged("ProjectGUID");
            }
        }

        #endregion

        #region 页面初始化
        public InvoiceInfoPage()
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

                if (this.NavigationContext.QueryString.ContainsKey("InvoiceID"))
                    int.TryParse(this.NavigationContext.QueryString["InvoiceID"], out this._invoiceID);

                if (this.NavigationContext.QueryString.ContainsKey("ContractID"))
                    int.TryParse(this.NavigationContext.QueryString["ContractID"], out this._contractID);
            }
        }

        //页面加载
        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            if (_invoiceID >= 0)
            {
                SetContract_Receiveable(_contractID);
                SetContract_AllReceiveable(_invoiceID, _contractID);
                SetInvoiceInfo();
                SetButtonStatus();
            }
            else
            {
                SetCreateButtonStatus();
                this.InvoiceInfoDataForm.CurrentItem = new Fina_Invoice();
                this.InvoiceInfoDataForm.BeginEdit();
            }
            SetFileBox();
        }



        //DataForm加载
        private void InvoiceInfoDataForm_ContentLoaded(object sender, DataFormContentLoadEventArgs e)
        {
            SetComboBoxStatus();
            SetCurrentFlowControl();
            ComboBox cb = this.InvoiceInfoDataForm.FindNameInContent("InvoiceStatusComboBox") as ComboBox;
            cb.IsEnabled = false;
            if (_invoiceID < 0)
            {
                cb.SelectedIndex = 0;
            }
        }

        //流程加载
        private void FlowWin_Unloaded(object sender, RoutedEventArgs e)
        {
            if ((sender as FlowWindow).IsSuccessStart)
            {
                InvoiceToolbar.StartButton.Visibility = Visibility.Collapsed;
                InvoiceFlowControl.Visibility = Visibility.Visible;
                InvoiceToolbar.GotoButton.Visibility = Visibility.Collapsed;
                SetInvoiceInfoByTransationGUID((InvoiceInfoDataForm.CurrentItem as Fina_Invoice).TransationGUID);
                _isNewInvoice = false;
                SetCurrentFlowControl();
                //SetPageBack();
                if (_invoiceID > 0)
                {
                    SetPageBack(_invoiceID, Convert.ToInt32((InvoiceInfoDataForm.CurrentItem as Fina_Invoice).ContractID));
                }
                InvoiceToolbar.DeleteButton.IsEnabled = false;
                
            }
            else if ((sender as FlowWindow).IsSuccessGoto)
            {
                InvoiceToolbar.GotoButton.Visibility = Visibility.Collapsed;
                SetInvoiceInfoByTransationGUID((InvoiceInfoDataForm.CurrentItem as Fina_Invoice).TransationGUID);
                SetCurrentFlowControl();
                SetPageBack(_invoiceID,Convert.ToInt32((InvoiceInfoDataForm.CurrentItem as Fina_Invoice).ContractID));
            }
            else if ((sender as FlowWindow).IsSuccessBack)
            {
                InvoiceToolbar.GotoButton.Visibility = Visibility.Collapsed;
                SetInvoiceInfoByTransationGUID((InvoiceInfoDataForm.CurrentItem as Fina_Invoice).TransationGUID);
                SetCurrentFlowControl();
                SetPageBack(_invoiceID, Convert.ToInt32((InvoiceInfoDataForm.CurrentItem as Fina_Invoice).ContractID));
            }
        }

        private void SetPageBack(int invoiceID,int contractID) 
        {
            string strUri = string.Format("/Views/FinanceManagement/InvoiceInfoPage.xaml" + "?ID={0}&Name={1}&Path={2}&Open={3}&InvoiceID={4}&ContractID={5}", _moduleID, "发票管理", _modulePath, _allowOpen, invoiceID, contractID);
            NavigationService.Navigate(new Uri((strUri), UriKind.Relative)); 
        }

        //设置DataGrid初始化状态
        private void SetGridControlData()
        {
            LoadOperation<Fina_HasReceived> lo = null;
            lo.Completed += (s, ev) =>
            {
                IEnumerator<Fina_HasReceived> ie = lo.Entities.GetEnumerator();
                if (lo.Entities.Count() > 0)
                {
                    while (ie.MoveNext())
                    {

                    }
                }
            };
        }
        #endregion

        #region 页面处理方法

        //根据合同ID查询出应付金额的总和
        public void SetContract_Receiveable(int contractID)
        {
            var load = this._fdc.Load(this._fdc.GetContractRevicedQuery(contractID));
            load.Completed += new EventHandler(GetContract_Receiveable_Completed);
        }

        //根据合同ID查询出应付金额实现
        private void GetContract_Receiveable_Completed(object sender, EventArgs e)
        {
            try
            {
                LoadOperation<spGetContractRevicedByCondition_Result> result = (LoadOperation<spGetContractRevicedByCondition_Result>)sender;
                _receivableAmount = 0;
                if (result.TotalEntityCount >= 1)
                {
                    foreach (spGetContractRevicedByCondition_Result amount in result.Entities)
                    {
                        _receivableAmount = Convert.ToDecimal(amount.ReceiveableAmount);
                    }
                }
                else
                {
                    _receivableAmount = 0;
                }
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.Message);
            }
        }

        //根据合同ID和发票ID查询出本和同里除了本条记录的剩下数据的金额总和
        public void SetContract_AllReceiveable(int invoiceID, int contractID)
        {
            var load = this._fdc.Load(this._fdc.GetAllReceiveableQuery(invoiceID, contractID));
            load.Completed += new EventHandler(GetContract_AllReceiveable_Completed);
        }

        //根据合同ID和发票ID查询出本和同里除了本条记录的剩下数据的金额总和实现
        private void GetContract_AllReceiveable_Completed(object sender, EventArgs e)
        {
            try
            {
                LoadOperation<spGetAllReceiveableAmount_Result> result = (LoadOperation<spGetAllReceiveableAmount_Result>)sender;
                _allReceivableAmount = 0;
                if (result.TotalEntityCount >= 1)
                {
                    foreach (spGetAllReceiveableAmount_Result amount in result.Entities)
                    {
                        _allReceivableAmount = Convert.ToDecimal(amount.AllReceiveableAmount);
                    }
                }
                else
                {
                    _allReceivableAmount = 0;
                }
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.Message);
            }
        }

        //根据发票ID查询出该条发票记录
        private void SetInvoiceInfo()
        {
            var load = this._fdc.Load(this._fdc.GetFina_InvoiceinfoByInvoiceIDQuery(_invoiceID));
            load.Completed += new EventHandler(load_Completed);
        }

        //根据发票ID查询出该条发票记录实现
        private void load_Completed(object sender, EventArgs e)
        {
            try
            {
                LoadOperation<Fina_Invoice> result = (LoadOperation<Fina_Invoice>)sender;
                this._invoiceCollection.Clear();
                if (result.TotalEntityCount >= 1)
                {
                    IEnumerator<Fina_Invoice> ie = result.Entities.GetEnumerator();
                    while (ie.MoveNext())
                    {
                        this._invoiceCollection.Add(ie.Current);
                    }
                    this.InvoiceInfoDataForm.ItemsSource = _invoiceCollection;
                }
                else
                {
                    this._invoiceCollection.Clear();
                }
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.Message);
            }
            try
            {
                LoadOperation<Fina_Invoice> res = (LoadOperation<Fina_Invoice>)sender;
                if (res.IsComplete && res.TotalEntityCount > 0)
                {
                    InvoiceInfoDataForm.CurrentItem = res.Entities.FirstOrDefault();
                    SetInvoiceInfoByTransationGUID((InvoiceInfoDataForm.CurrentItem as Fina_Invoice).TransationGUID);
                    SetCurrentFlowControl();
                    if (InvoiceInfoDataForm.CurrentItem != null && _modulePath != null)
                        myFileBox.Directory = Path.Combine(this._modulePath, (InvoiceInfoDataForm.CurrentItem as Fina_Invoice).InvoiceID.ToString());
                    //项目为开始
                    if ((InvoiceInfoDataForm.CurrentItem as Fina_Invoice).Status ==
                            (Int16)DataConfigModel.Instance.ProjectStatus["NotStart"].DatabaseValue &&
                        (InvoiceInfoDataForm.CurrentItem as Fina_Invoice).CreateUserID ==
                            WebContext.Current.User.UserID)
                    {
                        InvoiceToolbar.StartButton.Visibility = Visibility.Visible;
                    }
                }
                else if (res.HasError)
                {
                    ErrorWindow.CreateNew(res.Error.InnerException);
                }
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex);
            }
        }

        //根据流程ID查询出该发票流程
        public void SetInvoiceInfoByTransationGUID(string transationGUID)
        {
            var query = this._fdc.Load(this._fdc.GetFina_InvoiceBaseByGuIDQuery(transationGUID));
            query.Completed += new EventHandler(Query_Completed);
        }

        //根据流程ID查询出该发票流程实现
        private void Query_Completed(object sender, EventArgs e)
        {
            try
            {
                LoadOperation<Fina_Invoice> result = (LoadOperation<Fina_Invoice>)sender;
                if (result.IsComplete)
                {
                    IEnumerator ie = result.Entities.GetEnumerator();
                    while (ie.MoveNext())
                    {
                        this.Title = (ie.Current as Fina_Invoice).Title;
                        SetFlowControlData((ie.Current as Fina_Invoice).TransationGUID);
                        _invoiceGUID = (ie.Current as Fina_Invoice).TransationGUID;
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

        //根据合同ID查询出应付金额
        private void SetContractAllAmount(int convertID)
        {
            var load = this._fdc.Load(this._fdc.GetContractAllAmountQuery(Convert.ToInt32(convertID)));
            load.Completed += new EventHandler(GetContractAllAmount_Completed);
        }

        //根据合同ID查询出应付金额实现
        private void GetContractAllAmount_Completed(object sender, EventArgs e)
        {
            try
            {
                LoadOperation<spGetContractRevicedByCondition_Result> result = (LoadOperation<spGetContractRevicedByCondition_Result>)sender;
                this._contractAllAmount = 0;
                if (result.TotalEntityCount >= 1)
                {
                    foreach (spGetContractRevicedByCondition_Result amount in result.Entities)
                    {
                        _contractAllAmount = Convert.ToDecimal(amount.ReceiveableAmount);
                    }
                }
                else
                {
                    this._contractAllAmount = 0;
                }
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.Message);
            }
        }
        #endregion

        #region 设置控件状态

        //新建页面时按钮状态
        private void SetCreateButtonStatus()
        {
            this.InvoiceToolbar.CollapsedAllButton();
            this.InvoiceToolbar.SaveButton.Visibility = Visibility.Visible;
            this.InvoiceToolbar.CancelButton.Visibility = Visibility.Visible;
            this.InvoiceToolbar.RefreshButton.Visibility = Visibility.Visible;
            this.InvoiceToolbar.BackButton.Visibility = Visibility.Visible;
            this.InvoiceToolbar.SaveButton.IsEnabled = true;
            this.InvoiceToolbar.CancelButton.IsEnabled = false;
            this.InvoiceToolbar.RefreshButton.IsEnabled = true;
            this.InvoiceToolbar.BackButton.IsEnabled = true;
        }

        //修改页面时按钮状态
        private void SetButtonStatus()
        {
            this.InvoiceToolbar.CollapsedAllButton();
            this.InvoiceToolbar.ModifyButton.Visibility = Visibility.Visible;
            this.InvoiceToolbar.ModifyButton.IsEnabled = true;
            this.InvoiceToolbar.SaveButton.Visibility = Visibility.Visible;
            this.InvoiceToolbar.SaveButton.IsEnabled = true;
            this.InvoiceToolbar.CancelButton.Visibility = Visibility.Visible;
            this.InvoiceToolbar.CancelButton.IsEnabled = false;
            this.InvoiceToolbar.RefreshButton.Visibility = Visibility.Visible;
            this.InvoiceToolbar.RefreshButton.IsEnabled = true;
            this.InvoiceToolbar.BackButton.Visibility = Visibility.Visible;
            this.InvoiceToolbar.BackButton.IsEnabled = true;
        }

        //设置ComboBox加载数据
        private void SetComboBoxStatus()
        {
            Binding tempBinding;

            TextBlock tbWarning = (TextBlock)InvoiceInfoDataForm.FindNameInContent("tbWarning");
            tbWarning.DataContext = _ammountError;
            
            ComboBox InstitutionComboBox = (ComboBox)InvoiceInfoDataForm.FindNameInContent("InstitutionComboBox");
            InstitutionComboBox.ItemsSource = CommonDataModel.Instance.Institution;
            tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("InstitutionID");
            tempBinding.Mode = BindingMode.TwoWay;
            InstitutionComboBox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);

            ComboBox InvoicingUserComboBox = (ComboBox)InvoiceInfoDataForm.FindNameInContent("InvoicingUserComboBox");
            InvoicingUserComboBox.ItemsSource = CommonDataModel.Instance.SalesUser;
            tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("InvoicingUser");
            tempBinding.Mode = BindingMode.TwoWay;
            InvoicingUserComboBox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);


            ComboBox StatusComboBox = (ComboBox)InvoiceInfoDataForm.FindNameInContent("InvoiceStatusComboBox");
            StatusComboBox.ItemsSource = DictionaryModel.Instance.ProjectStatus;
            tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("Status");
            tempBinding.Mode = BindingMode.TwoWay;
            StatusComboBox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);
        }

        #endregion

        #region 页面事件响应

        //Toolbar按钮事件
        private void InvoiceToolbar_ToolbarAction(object sender, Lib.Helper.ToolbarEventArgs e)
        {
            if (e.ToolbarAction == Constants.ToolbarAction.Save)
            {
                SaveData();
            }
            else if (e.ToolbarAction == Constants.ToolbarAction.Cancel)
            {
                Cancel();
            }
            else if (e.ToolbarAction == Constants.ToolbarAction.Modify)
            {
                ModifyData();
            }
            else if (e.ToolbarAction == Constants.ToolbarAction.Back)
            {
                if (this.NavigationService.CanGoBack)
                {
                    this.NavigationService.GoBack();
                }
            }
            else if (e.ToolbarAction == Constants.ToolbarAction.Refresh)
            {
                RefreshData();
            }
            else if (e.ToolbarAction == Constants.ToolbarAction.Start)
            {
                StartProject();
            }
            else if (e.ToolbarAction == Constants.ToolbarAction.Goto)
            {
                SetFlowProject();
            }
        }

        //金额TextBox离开焦点事件
        private void Amount_LostFocus(object sender, RoutedEventArgs e)
        {
            TextBox tt = this.InvoiceInfoDataForm.FindNameInContent("Amount") as TextBox;
            if (tt.Text != "")
            {
                InvoiceValidate();
            }
            else
            {
                return;
            }
        }

        //合同ComboBox选择项改变事件
        private void ContractComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            ComboBox cb = this.InvoiceInfoDataForm.FindNameInContent("ContractComboBox") as ComboBox;
            SetContract_Receiveable(Convert.ToInt32(cb.SelectedValue));
            SetContractAllAmount(Convert.ToInt32(cb.SelectedValue));
            TextBox tt = this.InvoiceInfoDataForm.FindNameInContent("Amount") as TextBox;
            if (tt.Text != "")
            {
                InvoiceValidate();
            }
            else
            {
                return;
            }
            if (_invoiceID < 0)
            {
                cb.GotFocus += new RoutedEventHandler(Amount_GotFocus);
                cb.LostFocus += new RoutedEventHandler(Amount_LostFocus);
            }
            else
            {
                cb.GotFocus += new RoutedEventHandler(Amount_GotFocus);
                DataForm tempDataForm = InvoiceInfoDataForm;
                TextBlock tbWarning = (TextBlock)tempDataForm.FindNameInContent("tbWarning");
                if (tbWarning.Text != "")
                {
                    tbWarning.Text = null;
                }
            }
        }

        //金额TextBox获得焦点事件
        private void Amount_GotFocus(object sender, RoutedEventArgs e)
        {
            TextBox tt = this.InvoiceInfoDataForm.FindNameInContent("Amount") as TextBox;
            if (tt.Text != "")
            {
                InvoiceValidate();
            }
        }
        #endregion

        #region 公共方法

        //实现流程接口
        public void SetFlowControlData(string guid)
        {
            InvoiceFlowControl.GetFlowListByTransationGUID(guid);
        }

        //设置当前流程控制
        private void SetCurrentFlowControl()
        {
            if (_invoiceID > 0)
            {
                _flowContext.GetDealFlowByTransationGUID((InvoiceInfoDataForm.CurrentItem as Fina_Invoice).TransationGUID,
                     c =>
                     {
                         string currentUser = WebContext.Current.User.UserID + ",";
                         string dealUser = string.Empty;
                         if (c.Value != null)
                         {
                             dealUser = c.Value.ToDoUser + ",";
                         }
                         if ((dealUser.Contains(currentUser) || dealUser == ","))
                         {
                             InvoiceToolbar.GotoButton.Visibility = Visibility.Visible;
                         }
                         if (dealUser.Contains(currentUser))
                         {
                             InvoiceToolbar.ModifyButton.Visibility = Visibility.Visible;
                             InvoiceToolbar.SaveButton.Visibility = Visibility.Visible;
                         }
                         else
                         {
                             InvoiceToolbar.ModifyButton.Visibility = Visibility.Collapsed;
                             InvoiceToolbar.SaveButton.Visibility = Visibility.Collapsed;
                             //只是允许下载文件
                             myFileBox.DisableAllOperation();
                             myFileBox.AllowDownFile();
                         }

                     }, null);
            }
        }

        //校验金额
        private void InvoiceValidate()
        {
            DataForm tempDataForm = InvoiceInfoDataForm;
            if (_invoiceID > 0)
            {
                decimal totalMoney = _receivableAmount - _allReceivableAmount;
                TextBox tt = this.InvoiceInfoDataForm.FindNameInContent("Amount") as TextBox;
                if (Convert.ToDecimal(tt.Text) > totalMoney)
                {
                    TextBlock tbWarning = (TextBlock)tempDataForm.FindNameInContent("tbWarning");
                    tbWarning.Text =PageStrings.InvoicePage_AmountWaring;
                    this.InvoiceToolbar.SaveButton.IsEnabled = false;
                }
                else
                {
                    TextBlock tbWarning = (TextBlock)tempDataForm.FindNameInContent("tbWarning");
                    tbWarning.Text = null;
                    this.InvoiceToolbar.SaveButton.IsEnabled = true;
                }
            }
            else
            {
                SetError(tempDataForm);
            }
        }

        private void SetError(DataForm tempDataForm)
        {
            TextBox text = this.InvoiceInfoDataForm.FindNameInContent("Amount") as TextBox;
            if (_receivableAmount - _contractAllAmount < Convert.ToDecimal(text.Text))
            {
                TextBlock tbWarning = (TextBlock)tempDataForm.FindNameInContent("tbWarning");
                tbWarning.Text = PageStrings.InvoicePage_AmountWaring;
            }
            else
            {
                TextBlock tbWarning = (TextBlock)tempDataForm.FindNameInContent("tbWarning");
                tbWarning.Text = null;
            }
        }

        private void SetFileBox()
        {
            myFileBox.ModuleID = this._moduleID;
            myFileBox.AllowFileOpen = this._allowOpen;
        }
        #endregion 

        #region 实现INinanceControl接口

        private string _moduleSubID = "001";

        public string ModuleSubID
        {
            get { return _moduleSubID; }
            set { _moduleSubID = value; }
        }

        public int RealCollectionID
        {
            get
            {
                throw new NotImplementedException();
            }
            set
            {
                throw new NotImplementedException();
            }
        }

        public void CreateData()
        {
            throw new NotImplementedException();
        }

        public void ModifyData()
        {
            this.InvoiceInfoDataForm.BeginEdit();
            this.InvoiceToolbar.CancelButton.IsEnabled = true;
            this.InvoiceToolbar.SaveButton.IsEnabled = true;
            this.InvoiceToolbar.ModifyButton.IsEnabled = false;
        }

        public void SaveData()
        {
            if (this.InvoiceInfoDataForm.ValidateItem())
            {
                this.InvoiceInfoDataForm.CommitEdit();
                if ((InvoiceInfoDataForm.CurrentItem as Fina_Invoice).InvoiceID == 0)
                {
                    (InvoiceInfoDataForm.CurrentItem as Fina_Invoice).TransationGUID = Guid.NewGuid().ToString();
                    (InvoiceInfoDataForm.CurrentItem as Fina_Invoice).CreateTime = DateTime.Now;
                    (InvoiceInfoDataForm.CurrentItem as Fina_Invoice).CreateUserID = WebContext.Current.User.UserID;
                    _fdc.Fina_Invoices.Add(InvoiceInfoDataForm.CurrentItem as Fina_Invoice);
                    _fdc.SubmitChanges(c =>
                    {
                        if (c.HasError)
                        {
                            ErrorWindow.CreateNew(c.Error.InnerException);
                        }
                        else
                        {
                            if (c.IsComplete)
                            {
                                MessageBox.Show(PageStrings.InvoiceInfoPage_SaveData, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                                InvoiceToolbar.ModifyButton.IsEnabled = true;
                                InvoiceToolbar.SaveButton.IsEnabled = false;
                                InvoiceToolbar.CancelButton.IsEnabled = false;
                                InvoiceToolbar.StartButton.Visibility = Visibility.Visible;
                                InvoiceToolbar.StartButton.IsEnabled = true;
                                myFileBox.Visibility = Visibility.Visible;
                                myFileBox.Directory = Path.Combine(this._modulePath, (InvoiceInfoDataForm.CurrentItem as Fina_Invoice).InvoiceID.ToString());
                            }
                        }
                    }, null);
                }
                else
                {
                    _fdc.SubmitChanges(c =>
                    {
                        if (c.HasError)
                        {
                            ErrorWindow.CreateNew(c.Error);
                            InvoiceToolbar.SaveButton.IsEnabled = false;
                            InvoiceToolbar.ModifyButton.IsEnabled = true;
                        }
                        else
                        {
                            MessageBox.Show(PageStrings.RealCollectionInfoPageSaveCompleted, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                            InvoiceID = (this.InvoiceInfoDataForm.CurrentItem as Fina_Invoice).InvoiceID;
                            InvoiceToolbar.SaveButton.IsEnabled = false;
                            InvoiceToolbar.CancelButton.IsEnabled = false;
                            InvoiceToolbar.ModifyButton.IsEnabled = true;
                        }
                    }, null);
                }
            }
        }

        public bool DeleteData()
        {
            throw new NotImplementedException();
        }

        public void RefreshData()
        {
            Loaded += new RoutedEventHandler(Page_Loaded);
        }

        public void Cancel()
        {
            this.InvoiceInfoDataForm.CancelEdit();
            this.InvoiceToolbar.CancelButton.IsEnabled = false;
            this.InvoiceToolbar.SaveButton.IsEnabled = false;
            this.InvoiceToolbar.ModifyButton.IsEnabled = true;
        }

        public void Release()
        {
            throw new NotImplementedException();
        }

        public void StartProject()
        {

            string strUri = string.Format("/Views/FinanceManagement/InvoiceInfoPage.xaml" + "?ID={0}&Name={1}&Path={2}&Open={3}&InvoiceID={4}&ContractID={5}", _moduleID, "发票管理", _modulePath, _allowOpen, _invoiceID, _contractID);
            //流程控制窗口
            _invoiceWindow = new FlowWindow(_moduleID + _moduleSubID, true, (InvoiceInfoDataForm.CurrentItem as Fina_Invoice).TransationGUID,strUri);
            _invoiceWindow.Unloaded += new RoutedEventHandler(FlowWin_Unloaded);
            _invoiceWindow.Show();
        }

        public void SetFlowProject()
        {
            string strUri = string.Format("/Views/FinanceManagement/InvoiceInfoPage.xaml" + "?ID={0}&Name={1}&Path={2}&Open={3}&InvoiceID={4}&ContractID={5}", _moduleID, "发票管理", _modulePath, _allowOpen, _invoiceID, _contractID);
            //流程控制窗口
            _invoiceWindow = new FlowWindow(_moduleID + _moduleSubID, false, (InvoiceInfoDataForm.CurrentItem as Fina_Invoice).TransationGUID,strUri);
            _invoiceWindow.Unloaded += new RoutedEventHandler(FlowWin_Unloaded);
            _invoiceWindow.Show();
        }
        #endregion

        #region 实现INotifyPropertyChanged接口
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
