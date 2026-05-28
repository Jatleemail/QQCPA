using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Net;
using System.ServiceModel.DomainServices.Client;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Navigation;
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

namespace SageLightApplication.Views.FinanceManagement
{
    public partial class PayableInfoWindow : ChildWindow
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

        private string _customerTitle;

        public string CustomerTitle
        {
            get { return _customerTitle; }
            set { _customerTitle = value; }
        }
        private int realPayableID;

        public int RealPayableID
        {
            get { return realPayableID; }
            set { realPayableID = value; }
        }

        Button ContractBtn;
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
        public ObservableCollection<Fina_HasPayable> _hasPayableList = new ObservableCollection<Fina_HasPayable>();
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
        ProcedureDomainContext _prodc = new ProcedureDomainContext();
        /// <summary>
        /// 回收站--暂不做删除点击保存时，进行删除操作
        /// </summary>
        private List<Fina_HasPayable> DeleteHas = new List<Fina_HasPayable>();
        
        private int _contractID;

        public int ContractID
        {
            get { return _contractID; }
            set { _contractID = value; }
        }

        private bool? _isEdit;
        public bool? IsEdit
        {
            get { return _isEdit; }
            set { _isEdit = value; }
        }
        private double _errorDataFormRHight;

        private AmountError _ammountError = new AmountError();

        //记录是否初始化完成
        private bool _initialized = false;
        //全局变量实付金额付款
        public decimal? _realPayableAmmout = 0;

        #endregion 
        public PayableInfoWindow(string moduleID, string name, string path, bool isOpen, int realPayableID, bool isEdit)
        {
            InitializeComponent();
            _initialized = true;
            if (!WebContext.Current.User.IsAuthenticated)
            {
                MessageBox.Show("您没有权限进行修改");
                this.Close();
            }
            else
            {
                //已验证用户身份
                this.ModuleID = moduleID;
                this.FinanceModulePath = path;
                CustomerTitle = name;
                _allowOpen = isOpen;
                this.IsEdit = isEdit;
                this.RealPayableID = realPayableID;
            }
        }
        void OpenGridButtons()
        {
            HasPayableDataGrid.Columns[0].Visibility = System.Windows.Visibility.Visible;
        }
        void CloseGridButtons()
        {
            HasPayableDataGrid.Columns[0].Visibility = System.Windows.Visibility.Collapsed;
        }
        private void EditImage_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            this._realPayableAmmout = (RealPayableDataForm.CurrentItem as Fina_RealPayable).Amount;
            Fina_HasPayable selectItem = HasPayableDataGrid.SelectedItem as Fina_HasPayable;
            HasPayableWindow childwidown = new HasPayableWindow(ModuleID, string.Empty, FinanceModulePath, AllowOpen, selectItem, this.RealPayableID, this._realPayableAmmout ?? 0, this._hasPayableList.ToList());
            childwidown.Unloaded += childwidown_Unloaded;
            childwidown.Show();
        }
        private void ChildWindow_Loaded(object sender, RoutedEventArgs e)
        {
            SetToolbar();
            //为自定义校验WarningDataForm添加当前项
            this.WarningDataform.CurrentItem = _ammountError;
            if (realPayableID == 0)
            {
                //显示创建
                CreateData();
                SetGridControlData();
                InitButtonStatus();
                this.myFileBox.DisableAllOperation();
                FinanceToolbar.SaveButton.IsEnabled = true;
            }
            else
            {
                if (IsEdit ?? false)
                {
                    SetControlData();
                    InitButtonStatus();
                    OpenGridButtons();
                }
                else
                {
                    FinanceToolbar.Visibility = System.Windows.Visibility.Collapsed;
                    SetControlData();
                    this.myFileBox.AllowAllOperation();
                    CloseGridButtons();
                }
                this.Title = CustomerTitle;
            }
            SetFileBox();
        }
        #region 事件处理
        private void FinanceToolbar_ToolbarAction(object sender, ToolbarEventArgs e)
        {
            if (e.ToolbarAction == Constants.ToolbarAction.Save)
            {
                SaveData();
            }
            else if (e.ToolbarAction == Constants.ToolbarAction.Cancel)
            {
                this.RealPayableDataForm.CancelEdit();
                FinanceToolbar.CancelButton.IsEnabled = false;
                this.FinanceToolbar.SaveButton.IsEnabled = false;
                this.FinanceToolbar.ModifyButton.IsEnabled = true;
                this.FinanceToolbar.CreateButton.IsEnabled = true;
                SetGridControlData();
                IsEdit = false;
                CloseGridButtons();
            }
            else if (e.ToolbarAction == Constants.ToolbarAction.Modify)
            {
                this.RealPayableDataForm.BeginEdit();
                FinanceToolbar.ModifyButton.IsEnabled = false;
                EnableCombox(true);
                this.FinanceToolbar.CreateButton.IsEnabled = true;
                this.FinanceToolbar.SaveButton.IsEnabled = true;
                this.FinanceToolbar.CancelButton.IsEnabled = true;
                OpenGridButtons();
            }
            else if (e.ToolbarAction == Constants.ToolbarAction.Create)
            {
                this._realPayableAmmout = (RealPayableDataForm.CurrentItem as Fina_RealPayable).Amount;
                HasPayableWindow childwidown = new HasPayableWindow(ModuleID, string.Empty, FinanceModulePath, AllowOpen, new Fina_HasPayable(), this.realPayableID, this._realPayableAmmout ?? 0, this._hasPayableList.ToList());
                childwidown.Unloaded += childwidown_Unloaded;
                childwidown.Show();
            }
        }
        void childwidown_Unloaded(object sender, RoutedEventArgs e)
        {
            HasPayableWindow win = sender as HasPayableWindow;
            if (win.ReturnPayable != null)
            {
                if (win.ReturnPayable.HasPayableID != 0)
                {
                    Fina_HasPayable has = _hasPayableList.SingleOrDefault(it => it.HasPayableID == win.ReturnPayable.HasPayableID);
                    if (has != null)
                    {
                        int index = _hasPayableList.IndexOf(has);
                        _hasPayableList.Remove(has);
                        _hasPayableList.Insert(index, win.ReturnPayable);
                    }
                    else
                    {
                        _hasPayableList.Add(win.ReturnPayable);
                    }
                }
                else
                {
                    if (!string.IsNullOrEmpty(win.ReturnPayable.Title) && win.ReturnPayable.ContractID != 0 && win.ReturnPayable.ProjectID != 0)
                    {
                        _hasPayableList.Add(win.ReturnPayable);
                    }
                }
                OpenGridButtons();
            }
        }
        #endregion
        #region 增删改查

        private void SaveData()
        {
            RealPayableAndPayableValidate();
            try
            {
                if (WarningDataform.ValidateItem() && RealPayableDataForm.ValidateItem())
                {
                    //提交更改
                    this.RealPayableDataForm.CommitEdit();
                    //如果是新建实付
                    if ((RealPayableDataForm.CurrentItem as Fina_RealPayable).RealPayableID == 0)
                    {
                        (RealPayableDataForm.CurrentItem as Fina_RealPayable).CreateTime = DateTime.Now;
                        (RealPayableDataForm.CurrentItem as Fina_RealPayable).CreateUserID = WebContext.Current.User.UserID;
                        _financeContext.Fina_RealPayables.Add(RealPayableDataForm.CurrentItem as Fina_RealPayable);
                    }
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
                                this.RealPayableID = (RealPayableDataForm.CurrentItem as Fina_RealPayable).RealPayableID;
                                SaveHasReceivedData();
                            }
                        }
                    }, null);
                }
            }
            catch (Exception ex)
            {
                this.RealPayableDataForm.CancelEdit();
                ErrorWindow.CreateNew(ex.InnerException.ToString());
            }
        }

        private void SaveHasReceivedData()
        {
            foreach (Fina_HasPayable fh in _hasPayableList)
            {
                if (fh.HasPayableID == 0)
                {
                    fh.CreateTime = DateTime.Now;
                    fh.CreateUserID = WebContext.Current.User.UserID;
                    fh.RealPayableID = this.RealPayableID;
                    _financeContext.Fina_HasPayables.Add(fh);
                    SendInfoMess(fh.ProjectID ?? 0,fh.Amount??0);
                }
            }
            //提交新建的数据
            _financeContext.SubmitChanges(x =>
            {
                if (x.HasError)
                {
                    ErrorWindow.CreateNew(x.Error);
                }
                else
                {
                    if (x.IsComplete)
                    {
                        MessageBox.Show(PageStrings.FinancePage_SaveBasicInfoSuccess, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                        tempHasPayableList.Clear();
                        this.myFileBox.AllowAllOperation();
                        IsEdit = false;
                        InitButtonStatus();
                        this.RealPayableDataForm.CancelEdit();
                        CloseGridButtons();
                    }
                }
            }, null);
            #region 删除操作
            foreach (Fina_HasPayable fhs in DeleteHas)
            {
                if (fhs != null)
                {
                    _prodc.DeleteProcedure("Fina_HasPayable", fhs.HasPayableID, " and HasPayableID=" + fhs.HasPayableID);
                }
            }
            DeleteHas.Clear();
            #endregion
        }

        private void SendInfoMess(int projectid,decimal amount)
        {
            if (projectid == 0)
            {
                return;
            }
            else
            {
                _pdc.GetProjectNumber(projectid, lo =>
                {
                    if (lo.IsComplete)
                    {
                        //发通知
                        _sdc.SaveHasInfomation(projectid, string.Format(PageStrings.RealPayablePage_SendHasInfomationTitle, lo.Value), string.Format(PageStrings.RealPayablePage_SendHasInfomationContent, lo.Value, amount), WebContext.Current.User.UserID);
                    }
                }, null);
            }
        }
        #endregion
        //已付信息加载事件
        private void HasPayableQuery_Completed(object sender, EventArgs e)
        {
            LoadOperation<Fina_HasPayable> result = (LoadOperation<Fina_HasPayable>)sender;
            if (result.IsComplete)
            {
                _hasPayableList.Clear();
                foreach (Fina_HasPayable report in result.Entities)
                {
                    _hasPayableList.Add(report);
                }
                HasPayableDataGrid.ItemsSource = _hasPayableList;
            }
            else if (result.HasError)
            {
                ErrorWindow.CreateNew(result.Error.InnerException);
            }
        }

        #region 数据加载
        //实付信息DataForm中ComBox数据源加载
        private void RealPayableDataForm_ContentLoaded(object sender, DataFormContentLoadEventArgs e)
        {
            //初始化ComBox
            InitPayableTypeCombox();
            if (IsEdit ?? false)
            {
                this.RealPayableDataForm.BeginEdit();
                this.FinanceToolbar.ModifyButton.IsEnabled = false;
                EnableCombox(true);
                this.FinanceToolbar.CreateButton.IsEnabled = true;
                this.FinanceToolbar.SaveButton.IsEnabled = true;
                this.FinanceToolbar.CancelButton.IsEnabled = true;
            }
        }

        /// <summary>
        /// 设置文件管理控件
        /// </summary>
        private void SetFileBox()
        {
            myFileBox.ModuleID = this.ModuleID;
            myFileBox.AllowFileOpen = this._allowOpen;
        }

        #endregion

        #region 功能方法
        //校验实付与已付
        private void RealPayableAndPayableValidate() 
        {
            DataGrid tempDataGrid = this.HasPayableDataGrid;
            decimal totalMoney = 0;
            if (tempDataGrid.ItemsSource != null)
            {
                foreach (Fina_HasPayable temp in tempDataGrid.ItemsSource)
                {
                    decimal money = temp.Amount ?? 0;
                    totalMoney = money + totalMoney;
                }
            }
            if (this.RealPayableDataForm.CurrentItem != null)
            {
                Fina_RealPayable tempFR = (Fina_RealPayable)this.RealPayableDataForm.CurrentItem;
                _realPayableAmmout = tempFR.Amount;
            }
            TextBlock tbWarning = WarningDataform.FindNameInContent("tbWarning") as TextBlock;
            if (totalMoney != _realPayableAmmout)
            {
                if (tbWarning != null)
                {
                    tbWarning.Text = PageStrings.PayableInfoPage_MoneyNotEquals;
                }
            }
            else
            {
                if (tbWarning != null)
                {
                    tbWarning.Text = null;
                }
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
                FinanceToolbar.ModifyButton.Visibility = Visibility.Visible;
                FinanceToolbar.SaveButton.Visibility = Visibility.Visible;
                FinanceToolbar.CancelButton.Visibility = Visibility.Visible;  
            }
            FinanceToolbar.RefreshButton.Visibility = Visibility.Visible;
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
            if (InstitutionComboBox != null)
            {
                InstitutionComboBox.SelectionChanged += InstitutionComboBox_SelectionChanged;
                InstitutionComboBox.ItemsSource = CommonDataModel.Instance.Institution;
                tempBinding = new Binding();
                tempBinding.Path = new PropertyPath("InstitutionID");
                tempBinding.Mode = BindingMode.TwoWay;
                InstitutionComboBox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);
            }
        }
        SystemDomainContext _sdc = new SystemDomainContext();
        void InstitutionComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            Fina_RealPayable fr = RealPayableDataForm.CurrentItem as Fina_RealPayable;
            ComboBox InstitutionComboBox = sender as ComboBox;
            if (InstitutionComboBox != null && InstitutionComboBox.SelectedValue != null)
            {
                InitAccountComboBox(fr.InstitutionID ?? 0);
            }
        }
        void InitAccountComboBox(int InstitutionID)
        {
            //加载账户列表
            if (InstitutionID != 0)
            {
                ComboBox AccountComBox = (ComboBox)RealPayableDataForm.FindNameInContent("AccountComBox");
                _sdc.GetAccountByOrgID(InstitutionID, lo =>
                {
                    if (lo.IsComplete)
                    {
                        AccountComBox.ItemsSource = lo.Value;
                        Binding tempBinding = new Binding();
                        tempBinding.Path = new PropertyPath("AccountID");
                        tempBinding.Mode = BindingMode.TwoWay;
                        AccountComBox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);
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
                    SetGridControlData();
                    if (RealPayableDataForm.CurrentItem != null && _financeModulePath != null)
                        myFileBox.Directory = System.IO.Path.Combine(this._financeModulePath, (RealPayableDataForm.CurrentItem as Fina_RealPayable).RealPayableID.ToString());
                }
            };
        }
        private void InitButtonStatus()
        {
            this.FinanceToolbar.CollapsedAllButton();
            this.FinanceToolbar.CreateButton.Visibility = Visibility.Visible;
            this.FinanceToolbar.CreateButton.Content = "新建已付信息";
            this.FinanceToolbar.CreateButton.IsEnabled = false;
            this.FinanceToolbar.CancelButton.Visibility = Visibility.Visible;
            this.FinanceToolbar.CancelButton.IsEnabled = false;
            this.FinanceToolbar.ModifyButton.Visibility = Visibility.Visible;
            this.FinanceToolbar.ModifyButton.IsEnabled = true;
            this.FinanceToolbar.SaveButton.Visibility = Visibility.Visible;
            this.FinanceToolbar.SaveButton.IsEnabled = false;
        }

        //设置DataGrid初始化状态
        private void SetGridControlData()
        {
            Fina_RealPayable Fina_RealPayable = RealPayableDataForm.CurrentItem as Fina_RealPayable;
            if (Fina_RealPayable != null)
            {
                LoadOperation<Fina_HasPayable> lo = _financeContext.Load(this._financeContext.GetFina_HasPayableQuery().Where(it => it.RealPayableID == Fina_RealPayable.RealPayableID));
                lo.Completed += HasPayableQuery_Completed;
            }
            else
            {
                HasPayableDataGrid.ItemsSource = this._hasPayableList;
            }
        }

        public void CreateData()
        {
            this.myFileBox.DisableAllOperation();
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

        //启用Combox和Textbox
        private void EnableCombox(bool isUse) 
        {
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
        private void ModifyContractButton_Click(object sender, RoutedEventArgs e)
        {
            ContractBtn = (Button)sender; 
            ContractSelectedItem();
        }
        private void ContractSelectedItem()
        {
            string[] idArray = new string[] { };
            TextBox text = (TextBox)(((Grid)ContractBtn.Parent).FindName("ContractTextBox"));
            if (text != null && text.Tag != null)
            {
                idArray = text.Tag.ToString().Split(',');
            }
            ListBoxWithCheckBoxWindow ContractWindow = new ListBoxWithCheckBoxWindow(WindowSourceType.contract, idArray, true, false);
            ContractWindow.Unloaded += ContractWindow_Unloaded;
            ContractWindow.Show();
        }
        void ContractWindow_Unloaded(object sender, RoutedEventArgs e)
        {
            ListBoxWithCheckBoxWindow lbcb = sender as ListBoxWithCheckBoxWindow;
            List<object> list = lbcb.ReturnList;
            TextBox text = (TextBox)(((Grid)ContractBtn.Parent).FindName("ContractTextBox"));
            if (text != null && list.Count > 0)
            {
                foreach (spGetContract_BaseInfoByCondition_Result result in list)
                {
                    //todo
                    text.Tag = result.ContractID;
                    text.Text = result.NameWithNumber;
                }
                BindProjectComboBox(int.Parse(text.Tag.ToString()),ContractBtn);
            }
        }

        private void BindProjectComboBox(int ContractID,Button SelectButton)
        {
            Binding tempBinding;
            if (ContractBtn != null)
            {
                ComboBox ProjectCombox = (ComboBox)SelectButton.Tag;
                if (ContractID != 0)
                {
                    //初始化项目Combox信息
                    var load = this._financeContext.Load(this._financeContext.getProNumber_byContractIDQuery(ContractID));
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
                            ProjectCombox.ItemsSource = _projBaseInfolist;
                            tempBinding = new Binding();
                            tempBinding.Path = new PropertyPath("ProjectID");
                            tempBinding.Mode = BindingMode.TwoWay;
                            ProjectCombox.SelectedValuePath = "ProjectID";
                            ProjectCombox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);
                        }
                        else
                        {
                            _projBaseInfolist.Clear();
                            ProjectCombox.ItemsSource = _projBaseInfolist;
                        }
                    };
                }
            }
        }
        //子项删除操作
        private void Image_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (HasPayableDataGrid.SelectedItem != null)
            {
                Fina_HasPayable fh = HasPayableDataGrid.SelectedItem as Fina_HasPayable;
                MessageBoxResult result = MessageBox.Show(string.Format(PageStrings.HasPayableListPage_DeletingItem, fh.Title), OtherStrings.MessageBox_Title, MessageBoxButton.OKCancel);
                if (result == MessageBoxResult.OK)
                {
                    DeleteHas.Add(fh);
                    _hasPayableList.Remove(fh);
                }
            }
        }

        private void HasPayableDataGrid_LoadingRow(object sender, DataGridRowEventArgs e)
        {
            Fina_HasPayable fh = e.Row.DataContext as Fina_HasPayable;
            this.HasPayableDataGrid.Columns[1].GetCellContent(e.Row).HorizontalAlignment = HorizontalAlignment.Left;
            if (realPayableID == 0)
            {
                CloseGridButtons();
            }
            TextBlock contractNum = this.HasPayableDataGrid.Columns[3].GetCellContent(e.Row).FindName("ContractNum") as TextBlock;
            if (contractNum != null)
            {
                _cdc.GetContractNumber(fh.ContractID ?? 0, lo =>
                {
                    if (lo.IsComplete)
                    {
                        contractNum.Text = lo.Value;
                    }
                }, null);
            }
            TextBlock projectNum = this.HasPayableDataGrid.Columns[4].GetCellContent(e.Row).FindName("ProjectNum") as TextBlock;
            if (projectNum != null)
            {
                _pdc.GetProjectNumber(fh.ProjectID ?? 0, lo =>
                {
                    if (lo.IsComplete)
                    {
                        projectNum.Text = lo.Value;
                    }
                }, null);
            }
        }
    } 
}

