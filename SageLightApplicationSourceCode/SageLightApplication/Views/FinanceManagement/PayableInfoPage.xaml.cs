using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Navigation;
using SageLightApplication.Lib.Helper;
using SageLightApplication.Helpers;
using SageLightApplication.Web.Services;
using SageLightApplication.Web.Models;
using System.ServiceModel.DomainServices.Client;
using System.Collections;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Data;
using SageLightApplication.Lib.Definitions;
using SageLightApplication.Assets.Resources;
using SageLightApplication.Models;
using System.ComponentModel.DataAnnotations;
using SageLightApplication.Controls;


namespace SageLightApplication.Views.FinanceManagement
{
    public partial class PayableInfoPage : Page
    {

        #region 属性
        public string ModuleID = string.Empty;
        private string _financeModulePath = string.Empty;
        public string FinanceModulePath
        {
            get { return _financeModulePath; }
            set { _financeModulePath = value; }
        }
        private bool _allowOpen = false;
        public bool AllowOpen
        {
            get { return _allowOpen; }
            set { _allowOpen = value; }
        }
        private string _title;

        public string Title
        {
            get { return _title; }
            set { _title = value; }
        }
        private int realPayableID;

        public int RealPayableID
        {
            get { return realPayableID; }
            set { realPayableID = value; }
        }
        //存储新建实付信息数据库产生的RealPayableID
        private int newRealPayableID;

        public int NewRealPayableID
        {
            get { return newRealPayableID; }
            set { newRealPayableID = value; }
        }
        private INinanceControl _currentTabControl;
        private FinanceDomainContext _financeContext = new FinanceDomainContext();
        private ProjectDomainContext _pdc = new ProjectDomainContext();
        private CustomerDomainContext _cdc = new CustomerDomainContext();
        public ObservableCollection<Fina_HasPayable> _hasPayableList =
         new ObservableCollection<Fina_HasPayable>();
        public ObservableCollection<Fina_RealPayable> _realPayableInfoList =
           new ObservableCollection<Fina_RealPayable>();
        //存储临时的实付信息
        public ObservableCollection<Fina_RealPayable> _tempRealPayableInfoList =
          new ObservableCollection<Fina_RealPayable>();
        private ObservableCollection<viewProjectInfo> _projBaseInfolist;

        public ObservableCollection<viewProjectInfo> ProjBaseInfolist
        {
            get { return _projBaseInfolist; }
            set { _projBaseInfolist = value; }
        }
        //临时存储的合同CombBox
        List<SageLightComboBox> contractComboBox = new List<SageLightComboBox>();
        //临时存储的项目Combox
        List<ComboBox> projectComboBox = new List<ComboBox>();
        //临时存储付款类型Combox
        List<ComboBox> payTypeComboBox = new List<ComboBox>();
        //临时存储金额textBox
        List<TextBox> txtAmmout = new List<TextBox>();
         //临时存储付款标题
        List<TextBox> txtTitle = new List<TextBox>();
        //临时存储的支付对象类型Combox
        List<ComboBox> hasPayableTargetTypeComboBoxList = new List<ComboBox>();
        //临时存储的支付对象Combox
        List<ComboBox> hasPayableTargetComboBoxList = new List<ComboBox>();
        //临时存储其他支付对象textBox
        List<TextBox> txtPayTargetList = new List<TextBox>();
         //临时存储付款描述
        List<TextBox> txtDescription = new List<TextBox>();
        //存储临时的付款信息
        List<Fina_HasPayable> tempHasPayableList = new List<Fina_HasPayable>();
      

        private int _contractID;

        public int ContractID
        {
            get { return _contractID; }
            set { _contractID = value; }
        }

        private double _errorDataFormRHight;

        private AmountError _ammountError = new AmountError();

        //全局变量实付金额付款
        public decimal? _realPayableAmmout = 0;

        #endregion 

        #region 事件处理
        //页面执行时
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
                    this.ModuleID = this.NavigationContext.QueryString["ID"];

                if (this.NavigationContext.QueryString.ContainsKey("Name"))
                    this.Title = this.NavigationContext.QueryString["Name"];

                if (this.NavigationContext.QueryString.ContainsKey("Path"))
                    this._financeModulePath = this.NavigationContext.QueryString["Path"];

                if (this.NavigationContext.QueryString.ContainsKey("Open"))
                    this._allowOpen = this.NavigationContext.QueryString["Open"].ToLower() == "true" ? true : false;

                if (this.NavigationContext.QueryString.ContainsKey("RealPayableID"))
                    int.TryParse(this.NavigationContext.QueryString["RealPayableID"], out realPayableID);
            }
        }
       
        //支付对象选择事件
        private void HasPayableTargetTypeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            Binding tempBinding;
            ComboBox hasPayableTargetTypeComboBox = (ComboBox)sender;
            ComboBox hasPayableTargeteComboBox = (ComboBox)hasPayableTargetTypeComboBox.Tag;
            if (hasPayableTargetTypeComboBox.SelectedValue != null)
            {
                if ((short)hasPayableTargetTypeComboBox.SelectedValue == Convert.ToInt32(DataConfigModel.Instance.TargetTypeList["TargetUser"]))
                {
                    hasPayableTargeteComboBox.ItemsSource = CommonDataModel.Instance.AllUser;
                    tempBinding = new Binding();
                    tempBinding.Path = new PropertyPath("HasPayableTarget");
                    tempBinding.Mode = BindingMode.TwoWay;
                    hasPayableTargeteComboBox.SelectedValuePath = "UserID";
                    hasPayableTargeteComboBox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);
                }
                else if ((short)hasPayableTargetTypeComboBox.SelectedValue == Convert.ToInt32(DataConfigModel.Instance.TargetTypeList["TargetCustomer"]))
                {
                    SageLightComboBox sgbox = hasPayableTargeteComboBox as SageLightComboBox;
                    tempBinding = new Binding();
                    tempBinding.Path = new PropertyPath("HasPayableTarget");
                    tempBinding.Mode = BindingMode.TwoWay;
                    sgbox.SelectedValuePath = "CustID";
                    sgbox.DisplayMemberPath = "Name";
                    sgbox.IsShowFristItem = false;
                    sgbox.IsItemsPager = true;
                    sgbox.Type = "customer";
                    sgbox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);
                }
                else if ((short)hasPayableTargetTypeComboBox.SelectedValue == Convert.ToInt32(DataConfigModel.Instance.TargetTypeList["TargetChannel"]))
                {
                    SageLightComboBox sgbox = hasPayableTargeteComboBox as SageLightComboBox;
                    tempBinding = new Binding();
                    tempBinding.Path = new PropertyPath("HasPayableTarget");
                    tempBinding.Mode = BindingMode.TwoWay;
                    sgbox.SelectedValuePath = "ChannelID";
                    sgbox.DisplayMemberPath = "Name";
                    sgbox.IsShowFristItem = false;
                    sgbox.IsItemsPager = true;
                    sgbox.Type = "Channel";
                    sgbox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);
                }
                if ((short)hasPayableTargetTypeComboBox.SelectedValue == Convert.ToInt32(DataConfigModel.Instance.TargetTypeList["TargetAnother"]))
                {
                    hasPayableTargeteComboBox.Visibility = Visibility.Collapsed;
                    TextBox txt = hasPayableTargeteComboBox.Tag as TextBox;
                    txt.Visibility = Visibility.Visible;
                }
                else
                {
                    hasPayableTargeteComboBox.Visibility = Visibility.Visible;
                    TextBox txt = hasPayableTargeteComboBox.Tag as TextBox;
                    txt.Visibility = Visibility.Collapsed;
                }
            }
        }

        //合同选择项改变事件
        private void ContractCombox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            Binding tempBinding;
            ComboBox ContractComboBox = (ComboBox)sender;
            ComboBox cboProjectComboBox = (ComboBox)ContractComboBox.Tag;
            if (ContractComboBox.SelectedValue != null)
            {
                //初始化项目Combox信息
                var load = this._financeContext.Load(this._financeContext.getProNumber_byContractIDQuery(Convert.ToInt32(ContractComboBox.SelectedValue)));
                load.Completed += (s, ev) =>
                {
                    _projBaseInfolist = new ObservableCollection<viewProjectInfo>();
                    _projBaseInfolist.Clear();
                    IEnumerator<viewProjectInfo> ie = load.Entities.GetEnumerator();
                    if (load.Entities.Count() > 0)
                    {
                        while (ie.MoveNext())
                        {
                            _projBaseInfolist.Add(ie.Current);
                        }
                        cboProjectComboBox.ItemsSource = _projBaseInfolist;
                        tempBinding = new Binding();
                        tempBinding.Path = new PropertyPath("ProjectID");
                        tempBinding.Mode = BindingMode.TwoWay;
                        cboProjectComboBox.SelectedValuePath = "ProjectID";
                        cboProjectComboBox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);
                    }
                    else
                    {
                        _projBaseInfolist.Clear();
                        cboProjectComboBox.ItemsSource = _projBaseInfolist;
                    }
                };
            }
        }

        //toorbar点击事件
        private void FinanceToolbar_ToolbarAction(object sender, ToolbarEventArgs e)
        {
            if (e.ToolbarAction == Constants.ToolbarAction.Save)
            {
                SaveData();
            }
            else if (e.ToolbarAction == Constants.ToolbarAction.Cancel)
            {
                this.HasPayableDataGrid.CancelEdit();
                this.RealPayableDataForm.CancelEdit();
                this.HasPayableDataGrid.IsReadOnly = true;
                FinanceToolbar.CancelButton.IsEnabled=false;
                this.FinanceToolbar.SaveButton.IsEnabled = false;
                this.FinanceToolbar.ModifyButton.IsEnabled = true;
                this.FinanceToolbar.DeleteButton.IsEnabled = true;
                this.FinanceToolbar.CreateButton.IsEnabled = true;
                EnableCombox(false);
                this.WarningDataform.Visibility = Visibility.Collapsed;
                SetGridControlData();
            }
            else if (e.ToolbarAction == Constants.ToolbarAction.Modify)
            {
                this.HasPayableDataGrid.IsReadOnly = false;
                this.HasPayableDataGrid.BeginEdit();
                FinanceToolbar.ModifyButton.IsEnabled = false;
                EnableCombox(true);
                this.FinanceToolbar.CreateButton.IsEnabled = false;
                this.FinanceToolbar.DeleteButton.IsEnabled = false;
                this.FinanceToolbar.SaveButton.IsEnabled = true;
                this.FinanceToolbar.CancelButton.IsEnabled = true;
            }
            else if (e.ToolbarAction == Constants.ToolbarAction.Create)
            {
                this.HasPayableDataGrid.BeginEdit();
                this.HasPayableDataGrid.IsReadOnly = false;
                fhas = new Fina_HasPayable();
                if (this.realPayableID != 0)
                {
                    fhas.RealPayableID = this.realPayableID;
                }
                fhas.Title = PageStrings.PayableInfoPage_PleaseWrite;
                fhas.BalanceAmount = 0;
                fhas.RealPayableID = this.realPayableID;
                fhas.CreateTime = DateTime.Now;
                fhas.CreateUserID = WebContext.Current.User.UserID;
                _hasPayableList.Add(fhas);
                this.RealPayableDataForm.IsReadOnly = false;
                this.tempHasPayableList.Add(fhas);
                this.HasPayableDataGrid.BeginEdit();
                EnableCombox(true);
                this.FinanceToolbar.ModifyButton.IsEnabled = false;
                this.FinanceToolbar.DeleteButton.IsEnabled = false;
                this.FinanceToolbar.SaveButton.IsEnabled = true;
                this.FinanceToolbar.CancelButton.IsEnabled = true;
            }
            else if(e.ToolbarAction==Constants.ToolbarAction.Back)
            {
                if(this.NavigationService.CanGoBack)
                {
                    this.NavigationService.GoBack();
                }
            }
            else if(e.ToolbarAction==Constants.ToolbarAction.Delete)
            {
                DeleteData();
            }

        }
        #endregion
        #region 增删改查
        private void SaveData()
        {
            if (tempHasPayableList.Count() >= 1)
            {
                foreach (Fina_HasPayable fh in tempHasPayableList)
                {
                    if (fh.ContractID == null || fh.ProjectID == null || fh.Amount == null)
                    {
                        this.WarningDataform.Visibility = Visibility.Visible;
                        TextBlock tbWarning = (TextBlock)WarningDataform.FindNameInContent("tbCompleteWarning");
                        tbWarning.Text = PageStrings.PayableInfoPage_MoneyContractProjectBeCkecked;
                    }
                    else
                    {
                        TextBlock tbWarning = (TextBlock)WarningDataform.FindNameInContent("tbCompleteWarning");
                        tbWarning.Text = null;
                    }
                }
            }
            RealPayableAndPayableValidate();
            if (RealPayableDataForm.ValidateItem() && HasPayableDataGrid.IsValid && WarningDataform.ValidateItem())
            {
                FinanceToolbar.SaveButton.IsEnabled = false;
                FinanceToolbar.ModifyButton.IsEnabled = true;
                FinanceToolbar.CreateButton.IsEnabled = true;
                FinanceToolbar.DeleteButton.IsEnabled = true;
                this.HasPayableDataGrid.IsReadOnly = true;
                EnableCombox(false);
                //提交更改
                this.RealPayableDataForm.CommitEdit();
                this.HasPayableDataGrid.CommitEdit();

                //如果是新建实付
                if ((RealPayableDataForm.CurrentItem as Fina_RealPayable).RealPayableID == 0)
                {
                    (RealPayableDataForm.CurrentItem as Fina_RealPayable).CreateTime = DateTime.Now;
                    (RealPayableDataForm.CurrentItem as Fina_RealPayable).CreateUserID = WebContext.Current.User.UserID;
                    _financeContext.Fina_RealPayables.Add(RealPayableDataForm.CurrentItem as Fina_RealPayable);

                    _financeContext.SubmitChanges(c =>
                    {
                        if (c.HasError)
                        {
                            ErrorWindow.CreateNew(c.Error);
                        }
                        else
                        {
                            if (c.IsComplete)
                            {
                                newRealPayableID = (RealPayableDataForm.CurrentItem as Fina_RealPayable).RealPayableID;
                                realPayableID = newRealPayableID;
                                //将ID号
                                if (tempHasPayableList.Count() >= 1)
                                {
                                    foreach (Fina_HasPayable fh in tempHasPayableList)
                                    {
                                        fh.RealPayableID = newRealPayableID;
                                        _financeContext.Fina_HasPayables.Add(fh);
                                    }
                                }
                                //提交
                                _financeContext.SubmitChanges(x =>
                                {
                                    if (x.HasError)
                                    {
                                        ErrorWindow.CreateNew(x.Error);
                                        FinanceToolbar.SaveButton.IsEnabled = false;
                                    }
                                    else if (x.IsComplete)
                                    {
                                        MessageBox.Show(PageStrings.FinancePage_SavePayableInfoSuccess, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                                        tempHasPayableList.Clear();
                                    }

                                }, null);
                            }
                        }
                    }, null);
                }
                else
                {
                    RealPayableAndPayableValidate();
                    //如果添加了新的已付信息
                    if (tempHasPayableList.Count() >= 1)
                    {
                        foreach (Fina_HasPayable fh in tempHasPayableList)
                        {
                            _financeContext.Fina_HasPayables.Add(fh);
                        }
                    }
                    _financeContext.SubmitChanges(c =>
                    {
                        if (c.HasError)
                        {
                            ErrorWindow.CreateNew(c.Error);
                            FinanceToolbar.SaveButton.IsEnabled = true;
                        }
                        else
                        {
                            MessageBox.Show(PageStrings.FinancePage_SavePayableInfoSuccess, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                            realPayableID = (this.RealPayableDataForm.CurrentItem as Fina_RealPayable).RealPayableID;
                            tempHasPayableList.Clear();
                        }

                    }, null);
                }
            }
        }
        private void DeleteData()
        {
            if (this.HasPayableDataGrid.SelectedItem != null)
            {
                Fina_HasPayable selectedItem = HasPayableDataGrid.SelectedItem as Fina_HasPayable;
                LoadOperation<Fina_HasPayable> lo = _financeContext.Load(_financeContext.GetFina_HasPayableByRealCollectionIDQuery(selectedItem.HasPayableID));
                lo.Completed += (s, ev) =>
                {
                    if (lo.Entities.Count() > 0)
                    {
                        MessageBoxResult result = MessageBox.Show(string.Format(PageStrings.HasPayableListPage_DeletingItem, selectedItem.Title), OtherStrings.MessageBox_Title, MessageBoxButton.OKCancel);
                        if (result == MessageBoxResult.OK)
                        {
                            _financeContext.Fina_HasPayables.Remove(selectedItem);

                            _financeContext.SubmitChanges(c =>
                            {
                                if (c.IsComplete)
                                {
                                    _hasPayableList.Remove(selectedItem);
                                }
                            }, null);
                        }
                    }
                    else
                    {
                        MessageBox.Show(PageStrings.PayableInfoPage_DeleteHaspayable, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                    }
                };
            }
        }
        #endregion
        //已付信息Datagrid中Combox的绑定
        private void HasPayableDataGrid_LoadingRow(object sender, DataGridRowEventArgs e)
        {
            this.HasPayableDataGrid.Columns[6].GetCellContent(e.Row).HorizontalAlignment = HorizontalAlignment.Left;          
            Binding tempBinding;
            //项目编号
            ComboBox cbo = this.HasPayableDataGrid.Columns[4].GetCellContent(e.Row).FindName("ProjectCombox") as ComboBox;
            projectComboBox.Add(cbo);
            //初始化付款类型
            ComboBox cboHasPayType = this.HasPayableDataGrid.Columns[5].GetCellContent(e.Row).FindName("HasPayableTypeCombox") as ComboBox;
            cboHasPayType.ItemsSource = DictionaryModel.Instance.HasPayableType;
            payTypeComboBox.Add(cboHasPayType);
            tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("HasPayableType");
            tempBinding.Mode = BindingMode.TwoWay;
            cboHasPayType.SetBinding(ComboBox.SelectedValueProperty, tempBinding);
            //初始化合同信息
            SageLightComboBox cboContractType = this.HasPayableDataGrid.Columns[3].GetCellContent(e.Row).FindName("ContractCombox") as SageLightComboBox;
            contractComboBox.Add(cboContractType);
            tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("ContractID");
            tempBinding.Mode = BindingMode.TwoWay;
            cboContractType.SetBinding(ComboBox.SelectedValueProperty, tempBinding);
            cboContractType.Tag = cbo;
            //初始支付对象类型
            ComboBox cboHasPayableTargetType = this.HasPayableDataGrid.Columns[6].GetCellContent(e.Row).FindName("HasPayableTargetTypeComboBox") as ComboBox;
            cboHasPayableTargetType.ItemsSource = DictionaryModel.Instance.HasPayableTargetType;
            hasPayableTargetTypeComboBoxList.Add(cboHasPayableTargetType);
            tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("HasPayableTargetType");
            tempBinding.Mode = BindingMode.TwoWay;
            cboHasPayableTargetType.SetBinding(ComboBox.SelectedValueProperty, tempBinding);

            //将支付对象作为对象类型的Tag
            ComboBox hasPayableTargeteComboBox = this.HasPayableDataGrid.Columns[6].GetCellContent(e.Row).FindName("HasPayableTargeteComboBox") as ComboBox;
            hasPayableTargetComboBoxList.Add(hasPayableTargeteComboBox);
            cboHasPayableTargetType.Tag = hasPayableTargeteComboBox;
            //将其他文本框作为支付对象的Tag
            TextBox hasPayableTargetAnotherTextBox = this.HasPayableDataGrid.Columns[6].GetCellContent(e.Row).FindName("HasPayableTargetAnotherTextBox") as TextBox;
            txtPayTargetList.Add(hasPayableTargetAnotherTextBox);
            hasPayableTargeteComboBox.Tag = hasPayableTargetAnotherTextBox;
            //获得金额列信息
            TextBox txtAmt = this.HasPayableDataGrid.Columns[2].GetCellContent(e.Row).FindName("txtMoney") as TextBox;
            txtAmmout.Add(txtAmt);
            //获得标题列信息
            TextBox titleTxt = this.HasPayableDataGrid.Columns[1].GetCellContent(e.Row).FindName("txtTitle") as TextBox;
            txtTitle.Add(titleTxt);
            //获得描述信息
            TextBox desTxt = this.HasPayableDataGrid.Columns[7].GetCellContent(e.Row).FindName("txtDescription") as TextBox;
            txtDescription.Add(desTxt);
            if(realPayableID==0)
            {
                this.HasPayableDataGrid.IsReadOnly = false;
                EnableCombox(true);
            }
        }
        //已付信息加载事件
        private void HasPayableQuery_Completed(object sender, EventArgs e)
        {
            LoadOperation<Fina_HasPayable> result = (LoadOperation<Fina_HasPayable>)sender;
            if (result.IsComplete)
            {
                _hasPayableList.Clear();
                if (result.TotalEntityCount >= 1)
                {
                    foreach (Fina_HasPayable report in result.Entities)
                    {
                        _hasPayableList.Add(report);
                    }
                    HasPayableDataGrid.ItemsSource = _hasPayableList;
                }
            }
            else if (result.HasError)
            {
                ErrorWindow.CreateNew(result.Error.InnerException);
            }
        }

        #region 数据加载
        //构造
        public PayableInfoPage()
        {
            InitializeComponent();
        }

        //实付信息DataForm中ComBox数据源加载
        private void RealPayableDataForm_ContentLoaded(object sender, DataFormContentLoadEventArgs e)
        {
            //初始化ComBox
            InitPayableTypeCombox();
        }

        /// <summary>
        /// 设置文件管理控件
        /// </summary>
        private void SetFileBox()
        {
            myFileBox.ModuleID = this.ModuleID;
            myFileBox.AllowFileOpen = this._allowOpen;
        }

        //页面加载
        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            SetToolbar();
            //为自定义校验WarningDataForm添加当前项
            this.WarningDataform.CurrentItem = _ammountError;
          
            if (realPayableID == 0)
            {
                //显示创建
                CreateData();
                CreateGridData();
                InitButtonStatus();
                FinanceToolbar.SaveButton.IsEnabled = true;
            }
            else
            {
                SetControlData();
                SetGridControlData();
                InitButtonStatus();
            }
            SetFileBox();
        }
        #endregion

        #region 功能方法

        //校验金额
        private void PayableValidate()
        {
            DataGrid tempDataGrid = this.HasPayableDataGrid;
            decimal? contractTotalMoney = 0;
            //合同ID,项目ID，已付ID
            int cid = 0;
            int pid = 0;
            int hid = 0;
            int rid = 0;
            //校验项目（已付款项金额+录入付款金额）是否等于（项目应付金额）
            Fina_HasPayable selected = tempDataGrid.SelectedItem as Fina_HasPayable;
            if(selected!=null)
            {
                cid = Convert.ToInt32(selected.ContractID);
                pid = Convert.ToInt32(selected.ProjectID);
                hid =Convert.ToInt32(selected.HasPayableID);
                rid = Convert.ToInt32(selected.RealPayableID);
                if (selected.ContractID != 0 && pid != 0)
                {
                    _financeContext.Get_ContractTotalPayableMoney(pid, rid, c =>
                    {
                        //c[0]应付c[1]已付
                        if(c.IsComplete)
                        {
                            decimal[] _projectPayableAndHasPayable = c.Value;
                            //如果是新建
                            if(realPayableID==0)
                            {
                                foreach (Fina_HasPayable myTemp in tempDataGrid.ItemsSource)
                                {
                                    if (myTemp.ProjectID == pid)
                                    {
                                        contractTotalMoney += myTemp.Amount.GetValueOrDefault();
                                    }
                                }

                                if (contractTotalMoney > _projectPayableAndHasPayable[1])

                                {
                                    TextBlock tbTotalWarning = (TextBlock)WarningDataform.FindNameInContent("tbTotalWarning");
                                    tbTotalWarning.Text = string.Format(PageStrings.PayableInfoPage_OverPayableMoney, selected.Title);
                                }
                                else
                                {
                                    TextBlock tbTotalWarning = (TextBlock)WarningDataform.FindNameInContent("tbTotalWarning");
                                    tbTotalWarning.Text = null;
                                }
                            }
                           //如果是修改
                            if (realPayableID != 0)
                            {
                                foreach (Fina_HasPayable myTemp in tempDataGrid.ItemsSource)
                                {
                                    if (myTemp.ProjectID == pid)
                                    {
                                        contractTotalMoney += myTemp.Amount.GetValueOrDefault();
                                    }
                                }
                                if (_projectPayableAndHasPayable[0] == 0)
                                {
                                    TextBlock tbTotalWarning = (TextBlock)WarningDataform.FindNameInContent("tbTotalWarning");
                                    tbTotalWarning.Text = string.Format(PageStrings.PayableInfoPage_NoPayableInfo, selected.Title);
                                }
                                else
                                {
                                    if (_projectPayableAndHasPayable[1] < contractTotalMoney)
                                    {
                                        TextBlock tbTotalWarning = (TextBlock)WarningDataform.FindNameInContent("tbTotalWarning");
                                        tbTotalWarning.Text = string.Format(PageStrings.PayableInfoPage_OverPayableMoney, selected.Title);
                                    }
                                    else
                                    {
                                        TextBlock tbTotalWarning = (TextBlock)WarningDataform.FindNameInContent("tbTotalWarning");
                                        tbTotalWarning.Text = null;
                                    }

                                }
                            }
                        }
                    }, null);
                }
            }
        }
        //校验实付与已付
        private void RealPayableAndPayableValidate() 
        {
            decimal totalMoney = 0;
            foreach (Fina_HasPayable temp in HasPayableDataGrid.ItemsSource)
            {
                TextBox tt = (TextBox)HasPayableDataGrid.Columns[1].GetCellContent(temp).FindName("txtMoney");
                decimal money;
                if (!decimal.TryParse(tt.Text, out money))
                {
                    TextBlock tbWarning = (TextBlock)WarningDataform.FindNameInContent("tbWarning");
                    tbWarning.Text = PageStrings.PayableInfoPage_MoneyTypeError;
                    return;
                }
                totalMoney = money + totalMoney;
            }
            if (this.RealPayableDataForm.CurrentItem != null)
            {
                _realPayableAmmout = (this.RealPayableDataForm.CurrentItem as Fina_RealPayable).Amount;
                if (_realPayableAmmout == null)
                {
                    _realPayableAmmout = 0;
                }
            }
            if (totalMoney != _realPayableAmmout)
            {
                TextBlock tbWarning = (TextBlock)WarningDataform.FindNameInContent("tbWarning");
                tbWarning.Text = PageStrings.PayableInfoPage_MoneyNotEquals;
            }
            else
            {
                TextBlock tbWarning = (TextBlock)WarningDataform.FindNameInContent("tbWarning");
                tbWarning.Text = null;
            }
        }
        private void ParentDataform_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            this.HasPayableDataGrid.Margin = new Thickness(0, 5, 0, 5 + e.NewSize.Height - _errorDataFormRHight);
        }

        private void SetToolbar()
        {
            FinanceToolbar.CollapsedAllButton();
            FinanceToolbar.RefreshButton.Visibility = Visibility.Visible;
            bool[] _userPermissions = GetUserPermission.GetModulePermission(ModuleID);
            if (_userPermissions[1])
            {
                //有新增权限
                FinanceToolbar.CreateButton.Visibility = Visibility.Visible;
            }
            if (_userPermissions[3])
            {
                //有删除权限
                FinanceToolbar.DeleteButton.Visibility = Visibility.Visible;
                FinanceToolbar.ModifyButton.Visibility = Visibility.Visible;
                FinanceToolbar.SaveButton.Visibility = Visibility.Visible;
                FinanceToolbar.CancelButton.Visibility = Visibility.Visible;  
            }
            FinanceToolbar.RefreshButton.Visibility = Visibility.Visible;
            FinanceToolbar.BackButton.Visibility = Visibility.Visible;
        }
        
        //初始化Dataform中Combox
        private void InitPayableTypeCombox()
        {
            Binding tempBinding;
            ////付款方式
            //ComboBox PayableTypeComboBox = (ComboBox)RealPayableDataForm.FindNameInContent("PayableTypeComboBox");
            //PayableTypeComboBox.ItemsSource = DictionaryModel.Instance.PaymentType;
            //tempBinding = new Binding();
            //tempBinding.Path = new PropertyPath("RealPayableWay");
            //tempBinding.Mode = BindingMode.TwoWay;
            //PayableTypeComboBox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);
            //初始化机构
            ComboBox InstitutionComboBox = (ComboBox)RealPayableDataForm.FindNameInContent("InstitutionComBox");
            InstitutionComboBox.ItemsSource = CommonDataModel.Instance.Institution;
            tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("InstitutionID");
            tempBinding.Mode = BindingMode.TwoWay;
            InstitutionComboBox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);
            InstitutionComboBox.SelectionChanged += InstitutionComboBox_SelectionChanged;
        }
        SystemDomainContext _sdc = new SystemDomainContext();
        void InstitutionComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            ComboBox InstitutionComboBox = sender as ComboBox;
            if (InstitutionComboBox != null && InstitutionComboBox.SelectedValue != null)
            {
                //加载账户列表
                ComboBox AccountComBox = (ComboBox)RealPayableDataForm.FindNameInContent("AccountComBox");
                _sdc.GetAccountByOrgID(int.Parse(InstitutionComboBox.SelectedValue.ToString()), lo => {
                    if (lo.Value != null && lo.IsComplete)
                    {
                        AccountComBox.ItemsSource = lo.Value;
                        AccountComBox.SelectedIndex = 0;
                    }
                }, null);
            }
        }
      
        //设置控件初始化状态
        private void SetControlData()
        {
            LoadOperation<Fina_RealPayable> lo = _financeContext.Load(this._financeContext.GetFina_RealPayableByRealIDQuery(realPayableID));

            lo.Completed += (s, ev) =>
            {
                IEnumerator<Fina_RealPayable> ie = lo.Entities.GetEnumerator();
                if (lo.Entities.Count() > 0)
                {
                    RealPayableDataForm.CurrentItem = lo.Entities.FirstOrDefault();
                    _realPayableAmmout = lo.Entities.FirstOrDefault().Amount;
                    if (RealPayableDataForm.CurrentItem != null && _financeModulePath != null)
                        myFileBox.Directory = Path.Combine(this._financeModulePath, (RealPayableDataForm.CurrentItem as Fina_RealPayable).RealPayableID.ToString());
                }
            };
        }
        private void InitButtonStatus()
        {
            this.FinanceToolbar.CollapsedAllButton();
            this.FinanceToolbar.CreateButton.Visibility = Visibility.Visible;
            this.FinanceToolbar.CreateButton.IsEnabled = true;
            this.FinanceToolbar.CancelButton.Visibility = Visibility.Visible;
            this.FinanceToolbar.CancelButton.IsEnabled = false;
            this.FinanceToolbar.BackButton.Visibility = Visibility.Visible;
            this.FinanceToolbar.BackButton.IsEnabled = true;
            this.FinanceToolbar.DeleteButton.Visibility = Visibility.Visible;
            this.FinanceToolbar.DeleteButton.IsEnabled = true;
            this.FinanceToolbar.ModifyButton.Visibility = Visibility.Visible;
            this.FinanceToolbar.ModifyButton.IsEnabled = true;
            this.FinanceToolbar.SaveButton.Visibility = Visibility.Visible;
            this.FinanceToolbar.SaveButton.IsEnabled = false;
        }

        //设置DataGrid初始化状态
        private void SetGridControlData()
        {
            LoadOperation<Fina_HasPayable> lo = _financeContext.Load(this._financeContext.GetFina_HasPayableByRealIDQuery(realPayableID));
            lo.Completed += (s, ev) =>
            {
                IEnumerator<Fina_HasPayable> ie = lo.Entities.GetEnumerator();
                _hasPayableList.Clear();
                if (lo.Entities.Count()>0)
                {
                    while(ie.MoveNext())
                    {
                        _hasPayableList.Add(ie.Current);
                    }
                    this.HasPayableDataGrid.ItemsSource = _hasPayableList;
                    this.HasPayableDataGrid.UpdateLayout();
                    EnableCombox(false);
                    _errorDataFormRHight = this.WarningDataform.ActualHeight;
                }
            };
        }

        public void CreateData()
        {
            myFileBox.IsEnabled = false;
            //如果当前是空数据则直接创建新数据项
            if (RealPayableDataForm.CurrentItem != null)
            {
                //如果还在创建中则不需要再新创建对象
                if ((RealPayableDataForm.CurrentItem as Fina_RealPayable).RealPayableID != 0)
                {
                    RealPayableDataForm.CurrentItem = new Fina_RealPayable();
                }
            }
            else
            {
                RealPayableDataForm.CurrentItem = new Fina_RealPayable();
            }
            (RealPayableDataForm.CurrentItem as Fina_RealPayable).CreateTime = DateTime.Now;
            (RealPayableDataForm.CurrentItem as Fina_RealPayable).CreateUserID = WebContext.Current.User.UserID;
            this.FinanceToolbar.DeleteButton.IsEnabled = false;
            this.FinanceToolbar.ModifyButton.IsEnabled = false;
            this.FinanceToolbar.CancelButton.Visibility = Visibility.Visible;
            this.FinanceToolbar.CancelButton.IsEnabled = true;
            this.FinanceToolbar.SaveButton.IsEnabled = true;
            RealPayableDataForm.BeginEdit();
        }

        //创建时的DataGrid
        Fina_HasPayable fhas = new Fina_HasPayable();
        public void CreateGridData()
        {
            this.HasPayableDataGrid.ItemsSource = _hasPayableList;
            fhas.Title = PageStrings.PayableInfoPage_PleaseWrite;
            fhas.BalanceAmount = 0;
            fhas.CreateTime = DateTime.Now;
            fhas.CreateUserID = WebContext.Current.User.UserID;
            fhas.RealPayableID = (this.RealPayableDataForm.CurrentItem as Fina_RealPayable).RealPayableID;
            _hasPayableList.Add(fhas);
            this.tempHasPayableList.Add(fhas);
            this.HasPayableDataGrid.BeginEdit();
            this.FinanceToolbar.ModifyButton.IsEnabled = false;
            this.FinanceToolbar.SaveButton.IsEnabled = true;
            this.FinanceToolbar.CancelButton.IsEnabled = false;
            this.FinanceToolbar.DeleteButton.IsEnabled = false;
        }
        //启用Combox和Textbox
        private void EnableCombox(bool isUse) 
        {
            foreach (SageLightComboBox cboC in contractComboBox)
            {
                cboC.IsEnabled = isUse;
            }
            foreach (ComboBox cboP in projectComboBox)
            {
                cboP.IsEnabled = isUse;
            }
            foreach (ComboBox cboP in payTypeComboBox)
            {
                cboP.IsEnabled = isUse;
            }
            foreach (TextBox txt in txtAmmout)
            {
                txt.IsEnabled = isUse;
            }
            foreach (TextBox txtTtl in txtTitle)
            {
                txtTtl.IsEnabled = isUse;
            }
            foreach (TextBox txtDes in txtDescription)
            {
                txtDes.IsEnabled = isUse;
            }
            foreach(TextBox txtTarget in txtPayTargetList)
            {
                txtTarget.IsEnabled = isUse;
            }
            foreach(ComboBox cboTargetType in hasPayableTargetTypeComboBoxList)
            {
                cboTargetType.IsEnabled = isUse;
            }
            foreach(ComboBox cboTarget in hasPayableTargetComboBoxList)
            {
                cboTarget.IsEnabled = isUse;
            }
        }
        #endregion    
        
        //项目ComboBox选择项改变事件，与此项目应付值进行校验
        private void ProjectCombox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            PayableValidate();
        }

        private void txtTitle_GotFocus(object sender, RoutedEventArgs e)
        {
            if (realPayableID==0)
            {
              TextBox tb = sender as TextBox;
                if (tb.Text ==PageStrings.PayableInfoPage_PleaseWrite) 
                {
                    tb.Text = "";
                }
            }
          
        }

        private void txtMoney_LostFocus(object sender, RoutedEventArgs e)
        {
            if(this.WarningDataform.ValidateItem()==false)
            {
                PayableValidate();
            }
        }

        private void EditImgBtn_MouseLeftButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            ImgBtnVisbile("edit");
        }

        private void RemoveImgBtn_MouseLeftButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            ImgBtnVisbile("remove");
        }

        private void SaveImgBtn_MouseLeftButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            ImgBtnVisbile("save");
        }
        public void ImgBtnVisbile(string type)
        {
            StackPanel panel = this.HasPayableDataGrid.Columns[0].GetCellContent(this.HasPayableDataGrid.SelectedItem) as StackPanel;
            if (panel != null)
            {
                Image edit = panel.FindName("EditImgBtn") as Image;
                Image remove = panel.FindName("RemoveImgBtn") as Image;
                Image save = panel.FindName("SaveImgBtn") as Image;
                if (edit != null && remove != null && save != null)
                {

                    switch (type)
                    {
                        case "edit":
                            edit.Visibility = System.Windows.Visibility.Collapsed;
                            remove.Visibility = System.Windows.Visibility.Collapsed;
                            save.Visibility = System.Windows.Visibility.Visible;
                            break;
                        case "remove":
                            edit.Visibility = System.Windows.Visibility.Visible;
                            remove.Visibility = System.Windows.Visibility.Visible;
                            save.Visibility = System.Windows.Visibility.Collapsed;
                            break;
                        case "save":
                            edit.Visibility = System.Windows.Visibility.Visible;
                            remove.Visibility = System.Windows.Visibility.Visible;
                            save.Visibility = System.Windows.Visibility.Collapsed;
                            break;
                    }
                }
            }
        }
    } 
    
}
