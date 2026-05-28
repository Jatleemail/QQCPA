using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Navigation;
using SageLightApplication.Web.Services;
using SageLightApplication.Lib.Helper;
using SageLightApplication.Helpers;
using System.ServiceModel.DomainServices.Client;
using SageLightApplication.Web.Models;
using SageLightApplication.Models;
using SageLightApplication.Assets.Resources;
using System.ComponentModel;
using System.Windows.Data;
using System.IO;
using System.Collections.ObjectModel;
using System.Collections.Generic;
using SageLightApplication.Controls;
using SageLightApplication.Windows;
using SageLightApplication.Lib.Definitions;
using SageLightApplication.Views.ProjectManagement;
using System.Windows.Input;
using System.Text;
using System.Windows.Browser;
using SageLightApplication.Controls.Data;
using SageLightApplication.Lib.PopupMenu;
using SageLightApplication.Views.FinanceManagement;

namespace SageLightApplication.Views.CustomerManagement
{
    public partial class ContractWindow : ChildWindow
    {
        private string _moduleID = string.Empty;
        private string _modulePath = string.Empty;
        private bool _allowOpen = false;
        private SystemDomainContext _sys = new SystemDomainContext();
        private CustomerDomainContext _cdc = new CustomerDomainContext();
        private FinanceDomainContext _financeContext = new FinanceDomainContext();
        private ProjectDomainContext _pdc = new ProjectDomainContext();
        ProcedureDomainContext _proceduredc = new ProcedureDomainContext();
        //合同应付信息列表
        public ObservableCollection<Contract_Payable> _contracrPayableInfoList =
         new ObservableCollection<Contract_Payable>();
        public ObservableCollection<viewProjectInfo> _viewProjectList =
         new ObservableCollection<viewProjectInfo>();
        public ObservableCollection<Contract_Receiveable> _contractReceiveableInfoList =
         new ObservableCollection<Contract_Receiveable>();
        private int _contractID;
        //临时存储合同ID,用于新建应付信息
        private int _tempContractID;
        //记录是否初始化完成
        private bool _initialized = false;
        //记录tab在哪个页面
        private string _NowTab = "BaseInfoTabItem";

        private int _pageSize = 20;

        private bool _isServiceTarget;

        private ProjectDomainContext _projectContext = new ProjectDomainContext();
        private SystemDomainContext _sdc = new SystemDomainContext();
        private List<int> _selectedDeleteID = new List<int>();
        private const string _dataGridType = "System.Windows.Controls.DataGrid";
        private const string _webBrowserType = "System.Windows.Controls.WebBrowser";
        private const string _flowControlType = "SageLightApplication.Views.ProjectManagement.ProjectFlowControl";
        private Visibility _menuVisibility = Visibility.Collapsed;

        private PagedCollectionView _hasReceivePageView;

        public PagedCollectionView HasReceivePageView
        {
            get { return _hasReceivePageView; }
            set { _hasReceivePageView = value; }
        }

        private PagedCollectionView _hasPayablePageView;

        public PagedCollectionView HasPayablePageView
        {
            get { return _hasPayablePageView; }
            set { _hasPayablePageView = value; }
        }

        private PagedCollectionView _hasInvoicePageView;

        public PagedCollectionView HasInvoicePageView
        {
            get { return _hasInvoicePageView; }
            set { _hasInvoicePageView = value; }
        }

        /// <summary>
        /// 客户菜单显示选项
        /// </summary>
        public Visibility MenuVisibility
        {
            get { return _menuVisibility; }
            set
            {
                _menuVisibility = value;
                this.myToolbar.Visibility = value;
            }
        }

        private bool isEditor;
        /// <summary>
        /// 当前客户是否可编辑
        /// </summary>
        public bool IsEditor
        {
            get { return isEditor; }
            set { isEditor = value; }
        }
        private int _customerID = 0;
        /// <summary>
        /// 从客户中创建合同时，特需客户ID
        /// </summary>
        public int CustomerID
        {
            get { return _customerID; }
            set { _customerID = value; }
        }
        private int _channelID=0;
        /// <summary>
        /// 从客户中创建合同时，特需渠道ID
        /// </summary>
        public int ChannelID
        {
            get { return _channelID; }
            set { _channelID = value; }
        }
        private string _salesID;
        /// <summary>
        /// 从客户中创建合同时，特需业务人员ID
        /// </summary>
        public string SalesID
        {
            get { return _salesID; }
            set { _salesID = value; }
        }
        private Contract_BaseInfo _contractBaseInfo = new Contract_BaseInfo();
        #region 初始化页面
        public ContractWindow(string moduleID, string name, string path, bool isOpen, int contractID,int cusID,int CusChannelID,string CusSalesID)
        {
            InitializeComponent();
            myToolbar.ToolbarAction += new Controls.Toolbar.ToolbarClick(myToolbar_ToolbarAction);
           
            _initialized = true;
            _moduleID = moduleID;
            _modulePath = path;
            _allowOpen = isOpen;
            _contractID = contractID;
            _customerID = cusID;
            _channelID = CusChannelID;
            _salesID = CusSalesID;
        }

        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            SetToobar();
            SetFileBox();
            SetPageData();
            SetTabItemStatus();

            if (_contractID == -1)
            {
                myToolbar_ToolbarAction(myToolbar, new ToolbarEventArgs(Constants.ToolbarAction.Create, string.Empty));
                myFileBox.IsEnabled = false;
            }
            this.myToolbar.BBSButton.Visibility = Visibility.Collapsed;
            myToolbar.BackButton.Visibility = Visibility.Collapsed;
            if (MenuVisibility == System.Windows.Visibility.Collapsed)
            {
                if (CommonDataModel.Instance.ContractAdmin.Where(it => it.UserID == WebContext.Current.User.UserID) != null)
                {
                    this.myFileBox.AllowAllOperation();
                }
                else
                {
                    this.myFileBox.DisableAllOperation();
                }
            }
            else
            {
                this.myFileBox.AllowAllOperation();
            }
            //RolosValidation(string.Empty);
        }
        private void RolosValidation(string module)
        {
            string moduleId = this._moduleID;
            switch (module)
            {
                case "project":
                    moduleId = DataConfigModel.Instance.ModuleIDByPage["ProjectInfoPage"];
                    break;
            }
            var query = _sdc.Load(_sdc.GetSystemMenuQuery(WebContext.Current.User.UserRoles));
            query.Completed += (s, ev) =>
            {
                LoadOperation<Sys_Module> result = (LoadOperation<Sys_Module>)query;
                if (result.TotalEntityCount >= 1)
                {
                    List<Sys_Module> _allSystemModule = new List<Sys_Module>(result.Entities);
                    if (_allSystemModule.SingleOrDefault(it => it.ModuleID == moduleId) != null)
                    {
                        if (IsEditor)
                        {
                            MenuVisibility = System.Windows.Visibility.Visible;
                        }
                        else
                        {
                            MenuVisibility = System.Windows.Visibility.Collapsed;
                        }
                    }
                    else
                    {
                        MenuVisibility = System.Windows.Visibility.Collapsed;
                    }
                }
            };
        }
        private void SetCustomer()
        {
            //客户[CustomerTextBox]、销售渠道[ChannelTextBox]、业务人员[SalesTextBox]
            if (_customerID != 0)
            {
                TextBox customerText = (TextBox)this.BaseInfoDataForm.FindNameInContent("CustomerTextBox");
                Button modifyCustomersBtn = (Button)this.BaseInfoDataForm.FindNameInContent("ModifyCustomersButton");
                if (customerText != null)
                {
                    customerText.IsEnabled = false;
                    modifyCustomersBtn.IsEnabled = false;
                    customerText.Tag = _customerID;
                }
            }
            if (_channelID != 0)
            {
                TextBox channelText = (TextBox)this.BaseInfoDataForm.FindNameInContent("ChannelTextBox");
                if (channelText != null)
                {
                    channelText.IsEnabled = false;
                    channelText.Tag = _channelID;
                }
            }
            if (!string.IsNullOrEmpty(_salesID))
            {
                TextBox salesText = (TextBox)this.BaseInfoDataForm.FindNameInContent("SalesTextBox");
                if (salesText != null)
                {
                    salesText.IsEnabled = false;
                    salesText.Tag = _salesID;
                }
            }
        }

        private void BaseInfoDataForm_ContentLoaded(object sender, DataFormContentLoadEventArgs e)
        {
            SetBaseInfoDataFieldData();
        }

        private void DetailInfoDataForm_ContentLoaded(object sender, DataFormContentLoadEventArgs e)
        {
            SetDetailInfoDataFieldData();
        }

        //应付DataForm加载数据
        private void PayableInfoDataForm_ContentLoaded(object sender, DataFormContentLoadEventArgs e)
        {
            SetPayableDataFormCboData();
        }
        #endregion

        #region 设置页面内容
        /// <summary>
        /// 控制菜单控件
        /// </summary>
        private void SetToobar()
        {
            myFileBox.Visibility = Visibility.Visible;
            switch (_NowTab)
            {
                case "BaseInfoTabItem":
                    SetToobarInBaseInfo();
                    break;
                case "ReceiveableInfoTabItem":
                    myFileBox.Visibility = Visibility.Collapsed;
                    SetToobarInDetailInfo();
                    break;
                case "PayableInfoTabItem":
                    myFileBox.Visibility = Visibility.Collapsed;
                    SetToobarInPayableInfo();
                    break;
                case "HasInvoiceInfoTabItem":
                    myFileBox.Visibility = Visibility.Collapsed;
                    SetToobarInvoiceInfo();
                    break;
                case "ProjectInfoTabItem":
                    myFileBox.Visibility = Visibility.Collapsed;
                    SetToobarRelativeProjectInfo();
                    break;
                case "HasReceiveInfoTabItem":
                    myFileBox.Visibility = Visibility.Collapsed;
                    break;
                case "HasPayableInfoTabItem":
                    myFileBox.Visibility = Visibility.Collapsed;
                    break;
            }
        }

        private void SetButtonStatus()
        {
            switch (_NowTab)
            {
                case "BaseInfoTabItem":
                    SetButtonStatusInBaseInfo();
                    break;
                case "ReceiveableInfoTabItem":
                    SetButtonStatusInDetailInfo();
                    break;
                case "PayableInfoTabItem":
                    SetButtonStatusInPayableInfo();
                   break;
                case "HasInvoiceInfoTabItem":
                   SetButtonStatusInvoiceInfo();
                   break;
                case "ProjectInfoTabItem":
                   SetButtonStatusRelativeProjectInfo();
                   break;
            }
        }

        private void SetTabItemStatus()
        {
            for (int i = 0; i < ContractTabControl.Items.Count - 1; i++)
            {
                bool[] _userPermissions = GetUserPermission.GetModulePermission(_moduleID + "00" + (i+1).ToString());
                if (_userPermissions.Length > 0)
                {
                    if (!_userPermissions[0])
                    {
                        (ContractTabControl.Items[i] as TabItem).Visibility = Visibility.Collapsed;
                    }
                }
            }
        }

        //设置已收DataGrid初始化状态
        private void SetHasReceiceGridControlData()
        {
            
        }

        #region 当TAB在基本信息时
        private void SetToobarInBaseInfo()
        {
            myToolbar.ModifyButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.DeleteButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.SaveButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.CancelButton.Visibility = System.Windows.Visibility.Visible;
            bool[] _userPermissions = GetUserPermission.GetModulePermission(_moduleID + "001");
            if (_userPermissions.Length > 0)
            {
                if (!_userPermissions[1])
                {
                    //无新增权限
                    myToolbar.SaveButton.Visibility = System.Windows.Visibility.Collapsed;
                }
                if (!_userPermissions[2])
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
                else
                {
                }
                if (!_userPermissions[1] && !_userPermissions[2])
                {
                    myToolbar.CancelButton.Visibility = System.Windows.Visibility.Collapsed;
                }
            }
            //隐藏操作按钮
            myToolbar.PrintButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.ExportButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.BackButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.GotoButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.StartButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.BackButton.Visibility = System.Windows.Visibility.Collapsed;
            //初始化操作按钮状态
            SetButtonStatus();
        }

        /// <summary>
        /// 初始化操作按钮状态
        /// </summary>
        private void SetButtonStatusInBaseInfo()
        {
            if (!IsEditor)
            {
                myToolbar.CreateButton.IsEnabled = false;
                myToolbar.ModifyButton.IsEnabled = false;
                myToolbar.SaveButton.IsEnabled = false;
                myToolbar.CancelButton.IsEnabled = false;
                myToolbar.DeleteButton.IsEnabled = false;
            }
            else
            {
                myToolbar.CreateButton.IsEnabled = false;
                myToolbar.ModifyButton.IsEnabled = true;
                myToolbar.SaveButton.IsEnabled = false;
                myToolbar.CancelButton.IsEnabled = false;
                myToolbar.DeleteButton.IsEnabled = true;
            }
            if (this._cdc.HasChanges) myToolbar.CancelButton.IsEnabled = true;
            myBusyIndicator.IsBusy = false;
        }
        #endregion

        #region 当TAB在收款信息时
        private void SetToobarInDetailInfo()
        {
            myToolbar.CreateButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.ModifyButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.DeleteButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.SaveButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.CancelButton.Visibility = System.Windows.Visibility.Visible;
            bool[] _userPermissions = GetUserPermission.GetModulePermission(_moduleID + "002");
            if (_userPermissions.Length > 0)
            {
                if (!_userPermissions[1])
                {
                    //无新增权限
                    myToolbar.CreateButton.Visibility = System.Windows.Visibility.Collapsed;
                    myToolbar.SaveButton.Visibility = System.Windows.Visibility.Collapsed;
                }
                if (!_userPermissions[2])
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
                else
                {
                }
                if (!_userPermissions[1] && !_userPermissions[2])
                {
                    myToolbar.CancelButton.Visibility = System.Windows.Visibility.Collapsed;
                }
            }
            //隐藏操作按钮
            myToolbar.PrintButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.ExportButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.GotoButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.StartButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.BackButton.Visibility = System.Windows.Visibility.Collapsed;
            //初始化操作按钮状态
            SetButtonStatus();
        }

        /// <summary>
        /// 初始化操作按钮状态
        /// </summary>
        private void SetButtonStatusInDetailInfo()
        {
            myToolbar.CreateButton.IsEnabled = true;
            myToolbar.ModifyButton.IsEnabled = true;
            myToolbar.SaveButton.IsEnabled = false;
            myToolbar.CancelButton.IsEnabled = false;
            myToolbar.DeleteButton.IsEnabled = true;
            if (this._cdc.HasChanges) myToolbar.CancelButton.IsEnabled = true;
            myBusyIndicator.IsBusy = false;
        }
        #endregion

        #region 当TAB在付款信息Tab页时
        private void SetToobarInPayableInfo()
        {
            myToolbar.CollapsedAllButton();
            bool[] _userPermissions = GetUserPermission.GetModulePermission(_moduleID + "003");
            if (_userPermissions.Length > 0)
            {
                if (_userPermissions[1])
                {
                    //有新增权限
                    myToolbar.CreateButton.Visibility = System.Windows.Visibility.Visible;
                    myToolbar.SaveButton.Visibility = System.Windows.Visibility.Visible;
                    myToolbar.BackButton.Visibility = Visibility.Visible;
                    myToolbar.SaveButton.Visibility = Visibility.Visible;
                    myToolbar.CancelButton.Visibility = Visibility.Visible;

                }

                if (_userPermissions[2])
                {
                    //有修改权限
                    myToolbar.ModifyButton.Visibility = System.Windows.Visibility.Visible;
                }
                if (_userPermissions[3])
                {
                    //有删除权限
                    myToolbar.DeleteButton.Visibility = System.Windows.Visibility.Visible;
                }
                if (!_userPermissions[1] && !_userPermissions[2])
                {
                    myToolbar.CancelButton.Visibility = System.Windows.Visibility.Collapsed;
                }
            }
            //隐藏操作按钮
            myToolbar.PrintButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.ExportButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.RefreshButton.Visibility = Visibility.Visible;
            myToolbar.GotoButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.StartButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.BackButton.Visibility = Visibility.Collapsed;
            //初始化操作按钮状态
            SetButtonStatus();
        }

        /// <summary>
        /// 初始化操作按钮状态
        /// </summary>
        private void SetButtonStatusInPayableInfo()
        {
            myToolbar.CreateButton.IsEnabled = true;
            myToolbar.ModifyButton.IsEnabled = true;
            myToolbar.SaveButton.IsEnabled = false;
            myToolbar.CancelButton.IsEnabled = false;
            myToolbar.DeleteButton.IsEnabled = true;
            if (this._financeContext.HasChanges) myToolbar.CancelButton.IsEnabled = true;
            myBusyIndicator.IsBusy = false;
        }
        #endregion

        #region 当TAB在发票信息Tab页时
        private void SetToobarInvoiceInfo()
        {
            myToolbar.CollapsedAllButton();
            bool[] _userPermissions = GetUserPermission.GetModulePermission(_moduleID + "006");
            if (_userPermissions.Length > 0)
            {
                if (_userPermissions[1])
                {
                    //有新增权限
                    myToolbar.CreateButton.Visibility = System.Windows.Visibility.Visible;
                    myToolbar.SaveButton.Visibility = System.Windows.Visibility.Visible;
                    myToolbar.BackButton.Visibility = Visibility.Visible;
                    myToolbar.SaveButton.Visibility = Visibility.Visible;
                    myToolbar.CancelButton.Visibility = Visibility.Visible;

                }
                if (_userPermissions[2])
                {
                    //有修改权限
                    myToolbar.ModifyButton.Visibility = System.Windows.Visibility.Visible;
                }
                if (_userPermissions[3])
                {
                    //有删除权限
                    myToolbar.DeleteButton.Visibility = System.Windows.Visibility.Visible;
                }
                if (!_userPermissions[1] && !_userPermissions[2])
                {
                    myToolbar.CancelButton.Visibility = System.Windows.Visibility.Collapsed;
                }
            }
            //隐藏操作按钮
            myToolbar.PrintButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.ExportButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.RefreshButton.Visibility = Visibility.Visible;
            myToolbar.GotoButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.StartButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.BackButton.Visibility = Visibility.Collapsed;
            //初始化操作按钮状态
            SetButtonStatus();
        }

        /// <summary>
        /// 初始化操作按钮状态
        /// </summary>
        private void SetButtonStatusInvoiceInfo()
        {
            myToolbar.CreateButton.IsEnabled = true;
            myToolbar.ModifyButton.IsEnabled = false;
            myToolbar.SaveButton.IsEnabled = false;
            myToolbar.CancelButton.IsEnabled = false;
            myToolbar.DeleteButton.IsEnabled = false;
            if (this._financeContext.HasChanges) myToolbar.CancelButton.IsEnabled = true;
            myBusyIndicator.IsBusy = false;
        }
        #endregion

        #region 当TAB在项目信息Tab页时
        private void SetToobarRelativeProjectInfo()
        {
            myToolbar.CollapsedAllButton();
            bool[] _userPermissions = GetUserPermission.GetModulePermission(_moduleID + "007");
            if (_userPermissions.Length > 0)
            {
                if (_userPermissions[1])
                {
                    //有新增权限
                    myToolbar.CreateButton.Visibility = System.Windows.Visibility.Visible;
                    myToolbar.SaveButton.Visibility = System.Windows.Visibility.Visible;
                    myToolbar.BackButton.Visibility = Visibility.Visible;
                    myToolbar.SaveButton.Visibility = Visibility.Visible;
                    myToolbar.CancelButton.Visibility = Visibility.Visible;

                }
                if (_userPermissions[2])
                {
                    //有修改权限
                    myToolbar.ModifyButton.Visibility = System.Windows.Visibility.Visible;
                }
                if (_userPermissions[3])
                {
                    //有删除权限
                    myToolbar.DeleteButton.Visibility = System.Windows.Visibility.Visible;
                }
                if (!_userPermissions[1] && !_userPermissions[2])
                {
                    myToolbar.CancelButton.Visibility = System.Windows.Visibility.Collapsed;
                }
            }

            //隐藏操作按钮
            myToolbar.PrintButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.ExportButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.RefreshButton.Visibility = Visibility.Visible;
            myToolbar.GotoButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.StartButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.BackButton.Visibility = Visibility.Collapsed;
            //初始化操作按钮状态
            SetButtonStatus();
        }

        /// <summary>
        /// 初始化操作按钮状态
        /// </summary>
        private void SetButtonStatusRelativeProjectInfo()
        {
            myToolbar.CreateButton.IsEnabled = true;
            myToolbar.ModifyButton.IsEnabled = false;
            myToolbar.SaveButton.IsEnabled = false;
            myToolbar.CancelButton.IsEnabled = false;
            myToolbar.DeleteButton.IsEnabled = false;
            if (this._financeContext.HasChanges) myToolbar.CancelButton.IsEnabled = true;
            myBusyIndicator.IsBusy = false;
        }
        #endregion

        #region 当Tab已收页面时
        private void SetHasReceiveInfoTabItemInfo()
        {
            myToolbar.CollapsedAllButton();
            bool[] _userPermissions = GetUserPermission.GetModulePermission(_moduleID + "007");
            if (_userPermissions.Length > 0)
            {
                if (_userPermissions[1])
                {
                    //有新增权限
                    myToolbar.CreateButton.Visibility = System.Windows.Visibility.Visible;
                    myToolbar.SaveButton.Visibility = System.Windows.Visibility.Visible;
                    myToolbar.BackButton.Visibility = Visibility.Visible;
                    myToolbar.SaveButton.Visibility = Visibility.Visible;
                    myToolbar.CancelButton.Visibility = Visibility.Visible;

                }
                if (_userPermissions[2])
                {
                    //有修改权限
                    myToolbar.ModifyButton.Visibility = System.Windows.Visibility.Visible;
                }
                if (_userPermissions[3])
                {
                    //有删除权限
                    myToolbar.DeleteButton.Visibility = System.Windows.Visibility.Visible;
                }
                if (!_userPermissions[1] && !_userPermissions[2])
                {
                    myToolbar.CancelButton.Visibility = System.Windows.Visibility.Collapsed;
                }
            }

            //隐藏操作按钮
            myToolbar.PrintButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.ExportButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.RefreshButton.Visibility = Visibility.Visible;
            myToolbar.GotoButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.StartButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.BackButton.Visibility = Visibility.Collapsed;
            //初始化操作按钮状态
            SetButtonStatus();
        }
        #endregion

        /// <summary>
        /// 设置文件控件
        /// </summary>
        private void SetFileBox(string moduleID = null)
        {
            if (string.IsNullOrEmpty(moduleID))
            {
                moduleID = _moduleID;
            }
            myFileBox.ModuleID = moduleID;
            myFileBox.AllowFileOpen = this._allowOpen;
        }

        /// <summary>
        /// 设置页面级数据
        /// </summary>
        private void SetPageData()
        {
            if (_contractID != -1)
            {
                #region 加载基本信息
                List<int> contractIDs = new List<int>();
                contractIDs.Add(_contractID);
                var query = this._cdc.Load(_cdc.GetContractBaseInfoByContractIDQuery(contractIDs));
                query.Completed += new EventHandler(Query_Completed);
                #endregion
                LoadReceiveables();
                LoadPayables();
                myFileBox.IsEnabled = true;
                myBusyIndicator.IsBusy = true;
                myToolbar.CreateButton.IsEnabled = false; //点击后自动置灰
            }
            else
            {
                myFileBox.IsEnabled = false;
                _tempContractID = _contractID;
            }

            //加载已收数据
            HasReceivePageView = new PagedCollectionView(_financeContext.Fina_HasReceiveds);
            this._financeContext.Load(this._financeContext.GetFina_HasReceivedQuery().Where(it => it.ContractID == _contractID), LoadBehavior.RefreshCurrent, false);

            //加载已付数据
            HasPayablePageView = new PagedCollectionView(_financeContext.Fina_HasPayables);
            this._financeContext.Load(this._financeContext.GetFina_HasPayableQuery().Where(it => it.ContractID == _contractID), LoadBehavior.RefreshCurrent, false);

            //加载发票数据
            HasInvoicePageView = new PagedCollectionView(_financeContext.Fina_Invoices);
            this._financeContext.Load(this._financeContext.GetFina_InvoiceQuery().Where(it => it.ContractID == _contractID && it.Status != 263), LoadBehavior.RefreshCurrent, false);

            this.DataContext = this;
        }
        /// <summary>
        /// 加载合同应收信息
        /// </summary>
        void LoadReceiveables()
        {
            LoadOperation<Contract_Receiveable> clo = _cdc.Load(_cdc.GetContract_ReceiveableQuery().Where(it => it.ContractID == _contractID));
            clo.Completed += clo_Completed;
        }
        void clo_Completed(object sender, EventArgs e)
        {
            LoadOperation<Contract_Receiveable> lo = sender as LoadOperation<Contract_Receiveable>;
            if (lo.IsComplete)
            {
                _contractReceiveableInfoList.Clear();
                IEnumerator<Contract_Receiveable> ie = lo.Entities.GetEnumerator();
                while (ie.MoveNext())
                {
                    _contractReceiveableInfoList.Add(ie.Current);
                }
                ReceiveableInfoGrid.ItemsSource = _contractReceiveableInfoList;
                ReceiveableInfoGrid.SelectedIndex = 0;
            }
        }
        /// <summary>
        /// 加载合同应付信息
        /// </summary>
        void LoadPayables()
        {
            LoadOperation<Contract_Payable> lo = _cdc.Load(_cdc.GetContract_PayableQuery().Where(it => it.ContractID == _contractID));
            lo.Completed += lo_Completed;
        }
        void lo_Completed(object sender, EventArgs e)
        {
            LoadOperation<Contract_Payable> lo = sender as LoadOperation<Contract_Payable>;
            if (lo.IsComplete)
            {
                _contracrPayableInfoList.Clear();
                IEnumerator<Contract_Payable> ie = lo.Entities.GetEnumerator();
                while (ie.MoveNext())
                {
                    _contracrPayableInfoList.Add(ie.Current);
                }
                PayableInfoGrid.ItemsSource = _contracrPayableInfoList;
                PayableInfoDataForm.ItemsSource = _contracrPayableInfoList;
                PayableInfoGrid.SelectedIndex = 0;
            }
        }
        /// <summary>
        /// 设置数据
        /// </summary>
        private void SetBaseInfoDataFieldData()
        {
            #region 加载客户信息
            SetCustomer();
            #endregion
            //设置文件控件初始路径
            SetFileBoxPath();
            Binding tempBinding;
            Contract_BaseInfo cont = BaseInfoDataForm.CurrentItem as Contract_BaseInfo;
            if (_customerID != 0)
            {
                cont.Customers = _customerID.ToString();
            }
            if (_channelID != 0)
            {
                cont.ChannelID = _channelID;
            }
            if (!string.IsNullOrEmpty(_salesID))
            {
                cont.SalesUserID = _salesID;
            }
            TextBox customerText = (TextBox)this.BaseInfoDataForm.FindNameInContent("CustomerTextBox");
            if (customerText.Tag != null)
            {
                _cdc.GetSplitIDToName("Cust_Organization", customerText.Tag.ToString(), lo =>
                {
                    if (lo.IsComplete)
                    {
                        customerText.Text = lo.Value;
                    }
                }, null);
            }
            TextBox serviceText = (TextBox)this.BaseInfoDataForm.FindNameInContent("ServiceOrgTextBox");
            if (serviceText.Tag != null)
            {
                _cdc.GetSplitIDToName("Cust_Organization", serviceText.Tag.ToString(), lo =>
                    {
                        if (lo.IsComplete)
                        {
                            serviceText.Text = lo.Value;
                        }
                    }, null);
            }
            TextBox channelText = (TextBox)this.BaseInfoDataForm.FindNameInContent("ChannelTextBox");
            if (channelText.Tag != null)
            {
                if (channelText.Tag != null && int.Parse(channelText.Tag.ToString()) != 0)
                {
                    _cdc.GetSplitIDToName("Cust_Channel", channelText.Tag.ToString(), lo =>
                    {
                        if (lo.IsComplete)
                        {
                            if (lo.Value != null)
                            {
                                channelText.Text = lo.Value;
                            }
                        }
                    }, null);
                }
            }
            TextBox salesText = (TextBox)this.BaseInfoDataForm.FindNameInContent("SalesTextBox");
            if (salesText.Tag != null)
            {
                if (salesText.Tag != null && !string.IsNullOrEmpty(salesText.Tag.ToString()))
                {
                    _cdc.GetSplitIDToName("Sys_User", salesText.Tag.ToString(), lo =>
                    {
                        if (lo.IsComplete)
                        {
                            if (lo.Value != null)
                            {
                                salesText.Text = lo.Value;
                            }
                        }
                    }, null);
                }
            }
            TextBox institutionText = (TextBox)this.BaseInfoDataForm.FindNameInContent("InstitutionTextBox");
            if (institutionText.Tag != null)
            {
                if (institutionText.Tag != null && !string.IsNullOrEmpty(channelText.Tag.ToString()))
                {
                    _cdc.GetSplitIDToName("Sys_Institution", institutionText.Tag.ToString(), lo =>
                    {
                        if (lo.IsComplete)
                        {
                            if (lo.Value != null)
                            {
                                institutionText.Text = lo.Value;
                            }
                        }
                    }, null);
                }
            }
            //状态
            ComboBox typeCustStatus = (ComboBox)BaseInfoDataForm.FindNameInContent("statusComboBox");
            typeCustStatus.ItemsSource = DictionaryModel.Instance.ContractStatus;
            tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("Status");
            tempBinding.Mode = BindingMode.TwoWay;
            typeCustStatus.SetBinding(ComboBox.SelectedValueProperty, tempBinding);

            ////机构
            //ComboBox institutionComboBox = (ComboBox)BaseInfoDataForm.FindNameInContent("InstitutionComboBox");
            //institutionComboBox.ItemsSource = CommonDataModel.Instance.Institution;
            //tempBinding = new Binding();
            //tempBinding.Path = new PropertyPath("InstitutionID");
            //tempBinding.Mode = BindingMode.TwoWay;
            //institutionComboBox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);

            //年度列表
            ComboBox annualComboBox = (ComboBox)BaseInfoDataForm.FindNameInContent("AnnualComboBox");
            annualComboBox.ItemsSource = CommonDataModel.Instance.Annual;
        }

        private void SetDetailInfoDataFieldData()
        {
            //设置文件控件初始路径
            Contract_Receiveable tempppc = (Contract_Receiveable)ReceiveableDataForm.CurrentItem;
            SetFileBoxPath(tempppc.ContractID);

            Binding tempBinding;
            //收款类型
            ComboBox PayableTypeComboBox = (ComboBox)ReceiveableDataForm.FindNameInContent("ReceiveableTypeComboBox");
            PayableTypeComboBox.ItemsSource = DictionaryModel.Instance.PaymentType;
            tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("ReceiveableType");
            tempBinding.Mode = BindingMode.TwoWay;
            PayableTypeComboBox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);

            //加载项目
            TextBox ProjectTextBox = (TextBox)this.ReceiveableDataForm.FindNameInContent("ProjectTextBox");
            if (ProjectTextBox != null && ProjectTextBox.Tag != null && int.Parse(ProjectTextBox.Tag.ToString()) != 0)
            {
                int projectID = 0;
                int.TryParse(ProjectTextBox.Tag.ToString(), out projectID);
                _pdc.GetProjectNumber(projectID, lo =>
                {
                    if (lo.IsComplete)
                    {
                        if (lo.Value != null)
                        {
                            ProjectTextBox.Text = lo.Value ?? OtherStrings.NaNProjectNumber; ;
                        }
                    }
                }, null);
            }
        }

        #endregion

        #region 页面事件响应
        //DataGrid数据行加载
        private void PayableInfoGrid_LoadingRow(object sender, DataGridRowEventArgs e)
        {
            Contract_Payable cr = e.Row.DataContext as Contract_Payable;
            //金额列右对齐
            this.PayableInfoGrid.Columns[2].GetCellContent(e.Row).HorizontalAlignment = HorizontalAlignment.Right;
            TextBlock projectNum = this.PayableInfoGrid.Columns[1].GetCellContent(e.Row).FindName("ProjectNum") as TextBlock;
            if (projectNum != null)
            {
                _pdc.GetProjectNumber(cr.ProjectID??0, lo =>
                {
                    if (lo.IsComplete)
                    {
                        projectNum.Text = lo.Value;
                    }
                }, null);
            }
        }

        private void ReceivedGrid_LoadingRow(object sender, DataGridRowEventArgs e)
        {
            Contract_Receiveable cr = e.Row.DataContext as Contract_Receiveable;
            //金额列右对齐
            this.ReceiveableInfoGrid.Columns[2].GetCellContent(e.Row).HorizontalAlignment = HorizontalAlignment.Right;
            TextBlock projectNum = this.ReceiveableInfoGrid.Columns[1].GetCellContent(e.Row).FindName("ProjectNum") as TextBlock;
            if (projectNum != null)
            {
                _pdc.GetProjectNumber(cr.ProjectID ?? 0, lo =>
                {
                    if (lo.IsComplete)
                    {
                         projectNum.Text = lo.Value;
                    }
                }, null);
            }
        }
        /// <summary>
        /// Tab选择改变
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void ContractTabControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            TabControl temptc = (TabControl)sender;
            if (temptc != null)
            {
                TabItem nowTabItem = (TabItem)temptc.SelectedItem;
                if (nowTabItem != null && _initialized && !_NowTab.Equals(nowTabItem.Name))
                {
                    if (_contractID >= 0)
                    {
                        MessageBoxResult result;
                        if (myToolbar.SaveButton.IsEnabled == true)
                        {
                            result = MessageBox.Show(OtherStrings.TabChanged_NeedSave, OtherStrings.MessageBox_Title, MessageBoxButton.OKCancel);
                        }
                        else
                        {
                            result = MessageBoxResult.OK;
                        }

                        if (result == MessageBoxResult.OK)
                        {
                            _NowTab = nowTabItem.Name;
                            SetToobar();

                            //选项卡改变如正在修改数据放弃数据改动
                            BaseInfoDataForm.CancelEdit();
                            ReceiveableDataForm.CancelEdit();
                            PayableInfoDataForm.CancelEdit();
                            ReceiveableInfoGrid.SelectedIndex = -1;
                            if (_NowTab.Equals("BaseInfoTabItem"))
                            {
                                SetFileBoxPath();
                            }
                            else if (_NowTab.Equals("ProjectInfoTabItem"))
                            {
                                #region 判断当前用户是否有编辑合同的权限
                                //RolosValidation("project");
                                #endregion 
                            }
                        }
                        else
                        {
                            foreach (TabItem temp in temptc.Items)
                            {
                                if (temp.Name.Equals(_NowTab))
                                {
                                    temp.IsSelected = true;
                                    break;
                                }
                            }
                        }
                    }
                    else
                    {
                        MessageBox.Show(OtherStrings.NoCraeteRelatedIerms);
                        temptc.SelectedIndex = 0;
                    }
                }
            }
        }

        /// <summary>
        /// 选择了详细信息变动的一项
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void DetailInfoGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            ReceiveableDataForm.CancelEdit();
            SetButtonStatus();
            DataGrid tempdg = (DataGrid)sender;
            ReceiveableDataForm.CurrentItem = tempdg.SelectedItem as Contract_Receiveable;
        }


        /// <summary>
        /// 触发Toolbar事件
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void myToolbar_ToolbarAction(object sender, ToolbarEventArgs e)
        {
            switch (_NowTab)
            {
                case "BaseInfoTabItem":
                    ToolBarInBaseInf(sender, e);
                    break;
                case "ReceiveableInfoTabItem":
                    ToolBarInDetailInfo(sender, e);
                    break;
                case "PayableInfoTabItem":
                    ToolBarInPayableInfo(sender,e);
                    break;
                case "HasInvoiceInfoTabItem":
                    ToolBarInvoiceInfo(sender, e);
                    break;
                case "ProjectInfoTabItem":
                    ToolBarProjectInfo(sender, e);
                    break;
                case "HasReceiveInfoTabItem":
                    ToolHasReceiveInfo(sender, e);
                    break;
                case "HasPayableInfoTabItem":
                    ToolHasPayableInfo(sender, e);
                    break;
            }
        }
        /// <summary>
        //如果当前用户是应付信息创建者，则显示删除和修改
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void PayableInfoGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            PayableInfoDataForm.CancelEdit();
            SetButtonStatus();
            DataGrid tempdg = (DataGrid)sender;
            PayableInfoDataForm.CurrentItem = tempdg.SelectedItem as Contract_Payable;
        }

        //超链接数据点击事件
        private void InvocieHyperLink_Click(object sender, RoutedEventArgs e)
        {
            //string strUri = string.Format("/Views/FinanceManagement/InvoiceInfoPage.xaml" + "?ID={0}&Name={1}&Path={2}&Open={3}&InvoiceID={4}&ContractID={5}", _moduleID, Title, _modulePath, _allowOpen, (sender as HyperlinkButton).Tag.ToString(), (InvoiceGrid.SelectedItem as Fina_Invoice).ContractID);
            //this.NavigationService.Navigate(new Uri((strUri), UriKind.Relative));
            //LoadOperation<Sys_Module> clo = _sys.Load(
            //    _sys.GetSys_ModuleQuery().Where(it => it.ModuleID == DataConfigModel.Instance.ModuleIDByPage["InvoicePage"]), 
            //    c =>
            //    {
            //        InvoiceInfoWindow iiw = new InvoiceInfoWindow(DataConfigModel.Instance.ModuleIDByPage["InvoicePage"], 
            //            ((sender as HyperlinkButton).DataContext as spGetFina_InvoiceListByCondition_Result).Title, 
            //            c.Entities.FirstOrDefault().FilePath , 
            //            false, 
            //            ((sender as HyperlinkButton).DataContext as spGetFina_InvoiceListByCondition_Result).InvoiceID, 
            //            (int)(InvoiceGrid.SelectedItem as spGetFina_InvoiceListByCondition_Result).ContractID);
            //        iiw.Show();
            //    },null
            //    );
            InvoiceInfoWindow iiw = new InvoiceInfoWindow(DataConfigModel.Instance.ModuleIDByPage["InvoicePage"],
                ((sender as HyperlinkButton).DataContext as Fina_Invoice).Title,
                "/Finance/Invoice",
                false,
                ((sender as HyperlinkButton).DataContext as Fina_Invoice).InvoiceID,
                (int)(InvoiceGrid.SelectedItem as Fina_Invoice).ContractID);
            iiw.Show();
        }
       
        #region 当TAB在基本信息时
        private void ToolBarInBaseInf(object sender, ToolbarEventArgs e)
        {
            if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Create)
            {
                try
                {
                    Contract_BaseInfo tempco = new Contract_BaseInfo();
                    _contractID = -1;
                    tempco.ContractID = -1;
                    tempco.CreateUserID = WebContext.Current.User.UserID;
                    this.BaseInfoDataForm.CurrentItem = tempco;
                    BaseInfoDataForm.BeginEdit();
                    myToolbar.SaveButton.IsEnabled = true;
                    myToolbar.CancelButton.IsEnabled = true;
                    myToolbar.ModifyButton.IsEnabled = false;
                    myToolbar.DeleteButton.IsEnabled = false;
                }
                catch (Exception)
                {
                    MessageBox.Show(OtherStrings.CurrentItemNewItem);
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Modify)
            {
                if (BaseInfoDataForm.CurrentItem != null)
                {
                    BaseInfoDataForm.BeginEdit();
                    myToolbar.SaveButton.IsEnabled = true;
                    myToolbar.CancelButton.IsEnabled = true;
                    myToolbar.ModifyButton.IsEnabled = false;
                    myToolbar.DeleteButton.IsEnabled = false;
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Save)
            {
                if (BaseInfoDataForm.ValidateItem())
                {
                    myBusyIndicator.IsBusy = true;
                    Contract_BaseInfo cc = BaseInfoDataForm.CurrentItem as Contract_BaseInfo;
                    BaseInfoSaveData(cc);
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Delete)
            {
                if (BaseInfoDataForm.CurrentItem != null)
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
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Cancel)
            {
                BaseInfoDataForm.CancelEdit();
                SetButtonStatus();
                myToolbar.CancelButton.IsEnabled = false;
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Back)
            {
                //if (this.NavigationService.CanGoBack)
                //{
                //    this.NavigationService.GoBack();
                //}
            }
        }

        #region 多选编辑

        private object[] StringArrayToIntArray(string[] stringArray)
        {
            List<object> idslist = new List<object>();
            object[] idsint;
            for (int i = 0; i < stringArray.Length; i++)
            {
                int id = 0;
                int.TryParse(stringArray[i], out id);
                idslist.Add(id);
            }

            idsint = idslist.ToArray();
            return idsint;
        }

        private void ModifyChannelButton_Click(object sender, RoutedEventArgs e)
        {
            ChannelSelectedItem();
        }
        private void ModifySalesButton_Click(object sender, RoutedEventArgs e)
        {
            MultiSelectWindow userMSW;
            Contract_BaseInfo tempcb = BaseInfoDataForm.CurrentItem as Contract_BaseInfo;
            if (!string.IsNullOrEmpty(tempcb.SalesUserID))
            {
                string[] ids = tempcb.SalesUserID.Split(',');
                object[] idsint = StringArrayToIntArray(ids);
                userMSW = new MultiSelectWindow(idsint, Constants.MultiSelectItemType.UserByOrganization);
            }
            else
            {
                userMSW = new MultiSelectWindow(Constants.MultiSelectItemType.UserByOrganization, false);
            }

            userMSW.Unloaded += (s, te) =>
            {
                MultiSelectWindow tempmsw = s as MultiSelectWindow;
                if (tempmsw.DialogResult == true)
                {
                    tempcb.SalesUserID = tempmsw.ItemsToString(tempmsw.ItemStatusList);
                }
            };
            userMSW.Show();
        }
        private void ModifyServiceTargetButton_Click(object sender, RoutedEventArgs e)
        {
            _isServiceTarget = true;
            CustomerSelectedItem();
        }

        private void ModifyProjectButton_Click(object sender, RoutedEventArgs e)
        {
            ProjectSelectedItem();
        }
        private void ProjectSelectedItem()
        {
            string[] idArray = new string[] { };
            TextBox text = (TextBox)ReceiveableDataForm.FindNameInContent("ProjectTextBox");
            if (text != null && text.Tag != null)
            {
                idArray = text.Tag.ToString().Split(',');
            }
            ListBoxWithCheckBoxWindow ProjectWindow = new ListBoxWithCheckBoxWindow(WindowSourceType.project, idArray, true, false);
            ProjectWindow.Unloaded += ProjectWindow_Unloaded;
            ProjectWindow.Show();
        }

        void ProjectWindow_Unloaded(object sender, RoutedEventArgs e)
        {
            ListBoxWithCheckBoxWindow lbcb = sender as ListBoxWithCheckBoxWindow;
            List<object> list = lbcb.ReturnList;
            Contract_Receiveable tempcb = ReceiveableDataForm.CurrentItem as Contract_Receiveable;
            TextBox text = (TextBox)ReceiveableDataForm.FindNameInContent("ProjectTextBox");

            if (text != null && list.Count > 0)
            {
                foreach (spGetProjectListByCondition_Result result in list)
                {
                    tempcb.ProjectID = result.ProjectID;
                    text.Text = result.Number??OtherStrings.NaNProjectNumber;
                }
            }
        }

        private void PModifyProjectButton_Click(object sender, RoutedEventArgs e)
        {
            P_ProjectSelectedItem();
        }
        private void P_ProjectSelectedItem()
        {
            string[] idArray = new string[] { };
            TextBox text = (TextBox)PayableInfoDataForm.FindNameInContent("P_ProjectTextBox");
            if (text != null && text.Tag != null)
            {
                idArray = text.Tag.ToString().Split(',');
            }
            ListBoxWithCheckBoxWindow P_ProjectWindow = new ListBoxWithCheckBoxWindow(WindowSourceType.project, idArray, true, false);
            P_ProjectWindow.Unloaded += P_ProjectWindow_Unloaded;
            P_ProjectWindow.Show();
        }

        void P_ProjectWindow_Unloaded(object sender, RoutedEventArgs e)
        {
            ListBoxWithCheckBoxWindow lbcb = sender as ListBoxWithCheckBoxWindow;
            List<object> list = lbcb.ReturnList;
            Contract_Payable tempcb = PayableInfoDataForm.CurrentItem as Contract_Payable;
            TextBox text = (TextBox)PayableInfoDataForm.FindNameInContent("P_ProjectTextBox");
            if (text != null && list.Count > 0)
            {
                foreach (spGetProjectListByCondition_Result result in list)
                {
                    tempcb.ProjectID = result.ProjectID;
                    text.Text = result.Number;
                }
            }
        }
        private void ChannelSelectedItem()
        {
            string[] idArray = new string[] { };
            TextBox text = (TextBox)BaseInfoDataForm.FindNameInContent("ChannelTextBox");
            if (text != null && text.Tag != null)
            {
                idArray = text.Tag.ToString().Split(',');
            }
            ListBoxWithCheckBoxWindow ChannelWindow = new ListBoxWithCheckBoxWindow(WindowSourceType.channel, idArray, true, false);
            ChannelWindow.Unloaded += ChannelWindow_Unloaded;
            ChannelWindow.Show();
        }

        void ChannelWindow_Unloaded(object sender, RoutedEventArgs e)
        {
            ListBoxWithCheckBoxWindow lbcb = sender as ListBoxWithCheckBoxWindow;
            List<object> list = lbcb.ReturnList;
            Contract_BaseInfo tempcb = BaseInfoDataForm.CurrentItem as Contract_BaseInfo;
            TextBox text = (TextBox)BaseInfoDataForm.FindNameInContent("ChannelTextBox");

            if (text != null && list.Count > 0)
            {
                foreach (spGetCust_ChannelByCondition_Result result in list)
                {
                    tempcb.ChannelID = result.ChannelID;
                    text.Text = result.Name;
                }
            }
        }
        private void CustomerSelectedItem()
        {
            string[] idArray = new string[]{};
            TextBox text;
            bool isMultiSelect = false;
            if (!_isServiceTarget)
            {

                text = (TextBox)BaseInfoDataForm.FindNameInContent("CustomerTextBox");
            }
            else
            {
                text = (TextBox)BaseInfoDataForm.FindNameInContent("ServiceOrgTextBox");
                isMultiSelect = true;
            }
            if (text != null && text.Tag != null)
            {
                idArray = text.Tag.ToString().Split(',');
            }
            ListBoxWithCheckBoxWindow lbcb = new ListBoxWithCheckBoxWindow(WindowSourceType.customer, idArray, true, isMultiSelect);
            lbcb.Unloaded += lbcb_Unloaded;
            lbcb.Show();
        }

        void lbcb_Unloaded(object sender, RoutedEventArgs e)
        {
            ListBoxWithCheckBoxWindow lbcb = sender as ListBoxWithCheckBoxWindow;
            List<object> list = lbcb.ReturnList;
            Contract_BaseInfo tempcb = BaseInfoDataForm.CurrentItem as Contract_BaseInfo;
            TextBox text;
            TextBox text1 = (TextBox)BaseInfoDataForm.FindNameInContent("ChannelTextBox");
            TextBox text2 = (TextBox)BaseInfoDataForm.FindNameInContent("SalesTextBox");
            TextBox text4 = (TextBox)BaseInfoDataForm.FindNameInContent("ServiceOrgTextBox");
            if (!_isServiceTarget)
            {
                text = (TextBox)BaseInfoDataForm.FindNameInContent("CustomerTextBox");
            }
            else
            {
                text = (TextBox)BaseInfoDataForm.FindNameInContent("ServiceOrgTextBox");
            }

            if (text != null && list.Count > 0)
            {
                if (!_isServiceTarget)
                {
                    tempcb.Customers = string.Empty;
                }
                else
                {
                    tempcb.ServiceOrganization = string.Empty;
                }
                text.Text = string.Empty;
                foreach (spGetCust_OrganizationByCondition_Result result in list)
                {
                    int index = list.IndexOf(result);
                    if (index < list.Count - 1)
                    {
                        if (!_isServiceTarget)
                        {
                            tempcb.Customers += result.CustID + ",";
                            tempcb.ServiceOrganization += result.CustID + ",";
                            text4.Text += result.Name + "，";
                        }
                        else
                        {
                            tempcb.ServiceOrganization += result.CustID + ",";
                        } 
                        text.Text += result.Name + "，";
                    }
                    else
                    {
                        if (!_isServiceTarget)
                        {
                            tempcb.Customers += result.CustID;
                            tempcb.ServiceOrganization += result.CustID;
                            text4.Text += result.Name;
                        }
                        else
                        {
                            tempcb.ServiceOrganization += result.CustID;
                        }
                        text.Text += result.Name;
                    } 
                    if (!_isServiceTarget)
                    {
                        tempcb.ChannelID = result.Channel;
                        tempcb.SalesUserID = result.Sales;
                        text1.Text = result.ChannelName;
                        text2.Text = result.SalesName;
                    } 
                }
            }
        }

        private void ModifyCustomersButton_Click(object sender, RoutedEventArgs e)
        {
            _isServiceTarget = false;
            CustomerSelectedItem();
        }
    
        #endregion

        #endregion

        #region 当TAB在收款信息时
        private void ToolBarInDetailInfo(object sender, ToolbarEventArgs e)
        {
            if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Create)
            {
                if (_contractID != -1)
                {
                    Contract_Receiveable tempccd = new Contract_Receiveable();
                    tempccd.ContractID = _contractID;
                    tempccd.CreateUserID = WebContext.Current.User.UserID;
                    tempccd.CreateTime = DateTime.Now;
                    _contractReceiveableInfoList.Add(tempccd);
                    ReceiveableDataForm.CurrentItem = tempccd;
                    ReceiveableDataForm.BeginEdit();
                    myToolbar.SaveButton.IsEnabled = true;
                    myToolbar.CancelButton.IsEnabled = true;
                    myToolbar.ModifyButton.IsEnabled = false;
                    myToolbar.DeleteButton.IsEnabled = false;
                    myToolbar.CreateButton.IsEnabled = false;
                }
                else
                {
                    MessageBox.Show(PageStrings.ContractPage_BaseInfoNeedSave, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Modify)
            {
                if (ReceiveableDataForm.CurrentItem != null)
                {
                    ReceiveableDataForm.BeginEdit();
                    myToolbar.SaveButton.IsEnabled = true;
                    myToolbar.CancelButton.IsEnabled = true;
                    myToolbar.ModifyButton.IsEnabled = false;
                    myToolbar.DeleteButton.IsEnabled = false;
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Save)
            {
                if (ReceiveableDataForm.ValidateItem())
                {
                    myBusyIndicator.IsBusy = true;
                    Contract_Receiveable ccd = ReceiveableDataForm.CurrentItem as Contract_Receiveable;
                    DetailInfoSaveData(ccd);
                    myToolbar.ModifyButton.IsEnabled = true;
                    myToolbar.DeleteButton.IsEnabled = true;

                    //修改了应收信息，发短信财务人员
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Delete)
            {
                if (ReceiveableDataForm.CurrentItem != null)
                {
                    DeleteDetailInfoData();
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Cancel)
            {
                ReceiveableDataForm.CancelEdit();
                SetButtonStatus();
                myToolbar.CancelButton.IsEnabled = false;
                myToolbar.ModifyButton.IsEnabled = true;
                myToolbar.DeleteButton.IsEnabled = true;
                myToolbar.SaveButton.IsEnabled = false;
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Refresh)
            {
                myToolbar_ToolbarAction(sender, new ToolbarEventArgs(Constants.ToolbarAction.Cancel, string.Empty));
                SetPageData();
                SetButtonStatus();
            }
        }
        #endregion

        #region 当TAB在应付信息时
        private void ToolBarInPayableInfo(object sender, ToolbarEventArgs e)
        {
            if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Create)
            {
                if (_contractID != -1)
                {
                    Contract_Payable tempccd = new Contract_Payable();
                    tempccd.ContractID = _contractID;
                    tempccd.CreateUserID = WebContext.Current.User.UserID;
                    tempccd.CreateTime = DateTime.Now;
                    _contracrPayableInfoList.Add(tempccd);
                    PayableInfoGrid.ItemsSource = _contracrPayableInfoList;
                    PayableInfoDataForm.CurrentItem = tempccd;
                    PayableInfoDataForm.BeginEdit();                 
                    myToolbar.SaveButton.IsEnabled = true;
                    myToolbar.CancelButton.IsEnabled = true;
                    myToolbar.ModifyButton.IsEnabled = false;
                    myToolbar.DeleteButton.IsEnabled = false;
                    myToolbar.CreateButton.IsEnabled = false;
                }
                else
                {
                    MessageBox.Show(PageStrings.ContractPage_BaseInfoNeedSave, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Modify)
            {
                if (PayableInfoDataForm.CurrentItem != null)
                {
                    PayableInfoDataForm.BeginEdit();
                    myToolbar.SaveButton.IsEnabled = true;
                    myToolbar.CancelButton.IsEnabled = true;
                    myToolbar.ModifyButton.IsEnabled = false;
                    myToolbar.DeleteButton.IsEnabled = false;
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Save)
            {
                if (PayableInfoDataForm.ValidateItem())
                {
                    myBusyIndicator.IsBusy = true;
                    Contract_Payable selected = PayableInfoDataForm.CurrentItem as Contract_Payable;
                    PayableInfoSaveData(selected);
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Delete)
            {
                if (PayableInfoDataForm.CurrentItem != null)
                {
                    DeletePayableInfoData();
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Cancel)
            {
                PayableInfoDataForm.CancelEdit();
                SetButtonStatus();
                myToolbar.CancelButton.IsEnabled = false;
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Refresh)
            {
                myToolbar_ToolbarAction(sender, new ToolbarEventArgs(Constants.ToolbarAction.Cancel, string.Empty));
                SetPageData();
                SetButtonStatus();
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Back)
            {
                //if (this.NavigationService.CanGoBack)
                //{
                //    this.NavigationService.GoBack();
                //}
            }
        }
        #endregion

        #region 当TAB在发票信息时
        private void ToolBarInvoiceInfo(object sender, ToolbarEventArgs e)
        {
            if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Create)
            {
                InvoiceInfoWindow iiw = new InvoiceInfoWindow(
                    DataConfigModel.Instance.ModuleIDByPage["InvoicePage"],
                    "", "/Finance/Invoice", false, -1, -1);
                iiw.Show();
                //{
                //    MessageBox.Show(PageStrings.ContractPage_BaseInfoNeedSave, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                //}
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Modify)
            {

            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Save)
            {

            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Delete)
            {
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Cancel)
            {

            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Refresh)
            {

            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Back)
            {

            }
        }
        #endregion

        #region 当TAB在相关项目时
        /// <summary>
        /// 项目列表datatemplate展开
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e">datatemplate内部内容，包括控件对象</param>
        private void ProjectGrid_LoadingRowDetails(object sender, DataGridRowDetailsEventArgs e)
        {
            if ((e.DetailsElement as TabControl).SelectedContent != null)
            {
                int projectid = ((e.DetailsElement as TabControl).DataContext as spGetProjectListByCondition_Result).ProjectID;
                LoadOperation<Proj_ReportInfo> lo = this._projectContext.Load(this._projectContext.GetProj_ReportInfoByProjectIDQuery(projectid));
                lo.Completed += (s, ev) =>
                {
                    IEnumerator<Proj_ReportInfo> ie = lo.Entities.GetEnumerator();
                    if (lo.Entities.Count() > 0)
                    {
                        ObservableCollection<Proj_ReportInfo> projectList = new ObservableCollection<Proj_ReportInfo>();
                        while (ie.MoveNext())
                        {
                            projectList.Add(ie.Current);
                        }
                        (((e.DetailsElement as TabControl).Items[0] as TabItem).Content as DataGrid).ItemsSource = projectList;
                    }
                };
                string projectguid = ((e.DetailsElement as TabControl).DataContext as spGetProjectListByCondition_Result).TransationGUID;
                (((e.DetailsElement as TabControl).Items[1] as TabItem).Content as ProjectFlowControl).TransationGUID = projectguid;
            }
        }

        private void ToolBarProjectInfo(object sender, ToolbarEventArgs e)
        {
            if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Create)
            {
                ProjectInfoWindow piw = new ProjectInfoWindow(DataConfigModel.Instance.ModuleIDByPage["ProjectInfoPage"], "", "/Project/Project", _allowOpen, 0, 0, _contractBaseInfo.ContractID,_contractBaseInfo.ChannelID??0,int.Parse(_contractBaseInfo.SalesUserID));
                piw.Show();
                //{
                //    MessageBox.Show(PageStrings.ContractPage_BaseInfoNeedSave, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                //}
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Modify)
            {

            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Save)
            {

            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Delete)
            {
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Cancel)
            {

            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Refresh)
            {
                SetProjectDataGrid(_contractBaseInfo);
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Back)
            {

            }
        }

        private void ToolHasReceiveInfo(object sender, ToolbarEventArgs e)
        {
            if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Create)
            {
                RealCollectionInfoWindow pwin = new RealCollectionInfoWindow("004002", "新建实收信息", "/Finance/Collection", _allowOpen, 0, true,this._contractID);
                pwin.Title = "新建实收信息";
                pwin.Show();
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Modify)
            {

            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Save)
            {

            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Delete)
            {
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Cancel)
            {

            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Refresh)
            {
                SetProjectDataGrid(_contractBaseInfo);
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Back)
            {

            }
        }

        private void ToolHasPayableInfo(object sender, ToolbarEventArgs e)
        {
            if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Create)
            {
                PayableInfoWindow pwin = new PayableInfoWindow("004004", "新建实付信息", "/Finance/Payable", _allowOpen, 0, true);
                pwin.Title = "新建实付信息";
                pwin.Show();
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Modify)
            {

            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Save)
            {

            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Delete)
            {
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Cancel)
            {

            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Refresh)
            {
                SetProjectDataGrid(_contractBaseInfo);
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Back)
            {

            }
        }

        //显示指定项目的详细信息
        private void ProjectHyperLink_Click(object sender, RoutedEventArgs e)
        {
            //string strUri = string.Format("/Views/ProjectManagement/ProjectInfoPage.xaml" + "?ID={0}&Name={1}&Path={2}&Open={3}&ProjectID={4}&ForumID={5}", _moduleID, Title, _modulePath, _allowOpen, (sender as HyperlinkButton).Tag.ToString(), (ProjectGrid.SelectedItem as spGetProjectListByCondition_Result).BBSFormID);
            //this.NavigationService.Navigate(new Uri((strUri), UriKind.Relative));
            ProjectInfoWindow piw = new ProjectInfoWindow(DataConfigModel.Instance.ModuleIDByPage["ProjectInfoPage"],
                (sender as HyperlinkButton).Content.ToString(), "/Project/Project", _allowOpen, (int)((sender as HyperlinkButton).Tag), (ProjectGrid.SelectedItem as spGetProjectListByCondition_Result).BBSFormID.GetValueOrDefault(),0,0,0);
            piw.Show();
        }
        SageLightPopupMenu popupMenu;
        private void imgMenu_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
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
                spGetProjectListByCondition_Result selectItem = ProjectGrid.SelectedItem as spGetProjectListByCondition_Result;
                if (selectItem != null)
                {
                    LoadOperation<Proj_BaseInfo> lo = _projectContext.Load(_projectContext.GetProj_BaseInfoByProjectIDQuery(selectItem.ProjectID));
                    if (lo.IsComplete)
                    {
                        Proj_BaseInfo proinfo = lo.Entities.SingleOrDefault();
                        if (proinfo != null)
                        {
                            if (proinfo.CreateUserID == WebContext.Current.User.UserID)
                            {
                                MenuSettings.AddItemToMenus(popupMenu, 0, "ShareItemMenu", "共享设置", false, ImgShare_MouseLeftButtonUp, "/Assets/Resources/Icons/MenuIcon/Increase.png");
                                MenuSettings.AddItemToMenus(popupMenu, 1, "ModifyItemMenu", "修    改", false, Menu_ModifyItem, "/Assets/Resources/Icons/ActionIcon/edit.png");
                                MenuSettings.AddItemToMenus(popupMenu, 2, "RemoveItemMenu", "删    除", false, Menu_RemoveItem, "/Assets/Resources/Icons/ActionIcon/delete.png");
                            }
                            else if (proinfo.EditorID.Contains(WebContext.Current.User.UserID.ToString()))
                            {
                                MenuSettings.AddItemToMenus(popupMenu, 0, "ShareItemMenu", "共享设置", false, ImgShare_MouseLeftButtonUp, "/Assets/Resources/Icons/MenuIcon/Increase.png");
                                MenuSettings.AddItemToMenus(popupMenu, 0, "ModifyItemMenu", "修    改", false, Menu_ModifyItem, "/Assets/Resources/Icons/ActionIcon/edit.png");
                            }
                            if (popupMenu.Items.Count > 0)
                            {
                                popupMenu.TriggerLeftClick(sender, sender, e);
                            }
                        }
                    }
                }
            }
        }
        void ImgShare_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            spGetProjectListByCondition_Result selectItem = ProjectGrid.SelectedItem as spGetProjectListByCondition_Result;
            if (selectItem != null)
            {
                Windows.ShareWindow window = new Windows.ShareWindow(selectItem.ProjectID, Windows.ShareTable.Proj_BaseInfo);
                window.Show();
            }
        }

        void Menu_RemoveItem(object sender, MouseButtonEventArgs e)
        {
            if (ProjectGrid.SelectedItem != null)
            {
                spGetProjectListByCondition_Result selectItem = ProjectGrid.SelectedItem as spGetProjectListByCondition_Result;
                if (selectItem.Status == (Int16)DataConfigModel.Instance.ProjectStatus["NotStart"].DatabaseValue)
                {
                    MessageBoxResult result = MessageBox.Show(string.Format(PageStrings.ProjectListPage_DeleteingItem, selectItem.Name), OtherStrings.MessageBox_Title, MessageBoxButton.OKCancel);
                    if (result == MessageBoxResult.OK)
                    {
                        myBusyIndicator.IsBusy = true;
                        if (selectItem != null && !_selectedDeleteID.Contains(selectItem.ProjectID))
                        {
                            _selectedDeleteID.Add(selectItem.ProjectID);
                        }
                        //调用存储过程删除一个项目,如果成功删除，则从数据集合中移除该项目
                        this._projectContext.DeleteProjectByID(0, _selectedDeleteID, c =>
                        {
                            if (c.IsComplete && c.Value)
                            {
                                foreach (int i in _selectedDeleteID)
                                {
                                    //spGetProjectListByCondition_Result delObject = _projectCollection.Where(d => d.ProjectID == i).SingleOrDefault();
                                    //_projectCollection.Remove(delObject);
                                }
                            }
                            myBusyIndicator.IsBusy = false;
                        }, null);
                    }
                }
                else
                {
                    MessageBox.Show(PageStrings.ProjectListPage_RejectDelete, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                }
            }
        }

        void Menu_ModifyItem(object sender, MouseButtonEventArgs e)
        {
            spGetProjectListByCondition_Result selectItem = ProjectGrid.SelectedItem as spGetProjectListByCondition_Result;
            if (selectItem != null)
            {
                //完成跳转，进行修改
                //string strUri = string.Format("/Views/ProjectManagement/ProjectInfoPage.xaml" + "?ID={0}&Name={1}&Path={2}&Open={3}&ProjectID={4}&ForumID={5}", _moduleID, Title, _modulePath, _allowOpen, selectItem.ProjectID, (ProjectGrid.SelectedItem as spGetProjectListByCondition_Result).BBSFormID);
                //this.NavigationService.Navigate(new Uri((strUri), UriKind.Relative));
            }
        }

        private void SelectedCheckBox_Checked(object sender, RoutedEventArgs e)
        {
            _selectedDeleteID.Add((int)(sender as CheckBox).Tag);
        }

        private void SelectedCheckBox_Unchecked(object sender, RoutedEventArgs e)
        {
            if (_selectedDeleteID.Contains((int)(sender as CheckBox).Tag))
            {
                _selectedDeleteID.Remove((int)(sender as CheckBox).Tag);
            }
        }

        //在datapaper切换的时候，把checkbox设为false
        private void ProjectCheckBox_DataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if ((sender as CheckBox).Tag != null)
            {
                if (!_selectedDeleteID.Contains((int)(sender as CheckBox).Tag))
                {
                    (sender as CheckBox).IsChecked = false;
                }
                else
                {
                    (sender as CheckBox).IsChecked = true;
                }
            }
        }

        //private void BBSButton_Click(object sender, RoutedEventArgs e)
        //{
        //    if ((sender as HyperlinkButton).Tag != null)
        //    {
        //        StringBuilder jsStr = new StringBuilder();
        //        jsStr.Append("showModalDialog('");
        //        jsStr.AppendFormat(AppConfigModel.Instance.BbsForumURL, (sender as HyperlinkButton).Tag);
        //        jsStr.Append("',");
        //        jsStr.Append("'SageLightBBS',");
        //        jsStr.Append("'dialogWidth:640px;dialogHeight:480px;center:yes;help:no;resizable:no;status:no')");
        //        HtmlPage.Window.Eval(jsStr.ToString());
        //    }
        //}

        //private void ProjectFlowControl_Loaded(object sender, RoutedEventArgs e)
        //{
        //    string projectguid = (sender as ProjectFlowControl).Tag.ToString();
        //    (sender as ProjectFlowControl).TransationGUID = projectguid;
        //}
        #endregion
        #endregion

        #region 页面处理方法
        /// <summary>
        /// 对基本信息进行处理
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Query_Completed(object sender, EventArgs e)
        {
            try
            {
                myBusyIndicator.IsBusy = false;
                LoadOperation<Contract_BaseInfo> result = (LoadOperation<Contract_BaseInfo>)sender;
                if (result.IsComplete)
                {
                    if (result.TotalEntityCount >= 1)
                    {
                        Contract_BaseInfo tempsu;
                        tempsu = result.Entities.FirstOrDefault();
                        BaseInfoDataForm.CurrentItem = tempsu;
                        //获得合同编号填入窗口title
                        _cdc.GetContractNumber(tempsu.ContractID,
                            s =>
                            {
                                Title = s.Value;
                            }, null);
                        SetProjectDataGrid(tempsu);
                        _contractBaseInfo = tempsu;
                        //查询客户
                        //var query = this._cdc.Load(_cdc.GetCustomerByCustIDQuery(idList));
                        //query.Completed += new EventHandler(Query_GetCustomerByCustID);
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
        void SetProjectDataGrid(Contract_BaseInfo cInfo)
        {
            List<int> idList = new List<int>();
            if (cInfo != null)
            {
                string[] custIDstr = cInfo.Customers.Split(',');
                foreach (string strid in custIDstr)
                {
                    int id = 0;
                    int.TryParse(strid, out id);
                    idList.Add(id);
                }
                //获得该合同的相关项目
                List<string> filters = new List<string>();
                filters.Add("ContractID:" + cInfo.ContractID.ToString());
                var queryPro = this._projectContext.GetProjectsByCondition(WebContext.Current.User.UserID, true, false, 0, 1, filters);
                queryPro.Completed += new EventHandler(ProjectListQuery_Completed);
            }
        }

        void ProjectListQuery_Completed(object sender, EventArgs e)
        {
            try
            {
                myBusyIndicator.IsBusy = false;
                InvokeOperation<List<spGetProjectListByCondition_Result>> result = (InvokeOperation<List<spGetProjectListByCondition_Result>>)sender;
                if (result.HasError)
                {
                    ErrorWindow.CreateNew(result.Error.InnerException);
                }
                else if (result.IsComplete)
                {
                    List<spGetProjectListByCondition_Result> tempcos = result.Value;
                    ProjectGrid.ItemsSource = tempcos;
                }
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.InnerException);
            }
        }

        private void Query_GetCustomerByCustID(object sender, EventArgs e)
        {
            try
            {
                LoadOperation<Cust_Organization> result = (LoadOperation<Cust_Organization>)sender;
                if (result.IsComplete)
                {
                    if (result.TotalEntityCount >= 1)
                    {
                        List<Cust_Organization> tempsu;
                        tempsu = result.Entities.ToList<Cust_Organization>();
                        //显示客户名称
                        TextBox custBox = (TextBox)BaseInfoDataForm.FindNameInContent("CustomerTextBox");
                        if (custBox != null)
                        {
                            custBox.Text = tempsu[0].Name;
                        }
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

        /// <summary>
        /// 设置文件控件目录
        /// </summary>
        private void SetFileBoxPath(int pathID = 0)
        {
            switch (_NowTab)
            {
                case "BaseInfoTabItem":
                    SetFileBox(_moduleID + "001");
                    myFileBox.Directory = Path.Combine(this._modulePath, _contractID.ToString() + "\\ContractInfFile");
                    break;
                case "ReceiveableInfoTabItem":
                    SetFileBox(_moduleID + "002");
                    myFileBox.Directory = Path.Combine(this._modulePath, _contractID.ToString() + "\\DetailInfoFile\\" + pathID.ToString());
                    break;
                case "PayableInfoTabItem":
                    SetFileBox(_moduleID + "003");
                    myFileBox.Directory = Path.Combine(this._modulePath, _contractID.ToString() + "\\PayableInfoFile\\" + pathID.ToString());
                    break;
            }
        }

        //初始化合同信息DataForm中ComBox
        private void SetPayableDataFormCboData()
        {
            Binding tempBinding;
            //加载项目
            TextBox p_ProjectTextBox = (TextBox)this.PayableInfoDataForm.FindNameInContent("P_ProjectTextBox");
            if (p_ProjectTextBox != null && p_ProjectTextBox.Tag != null && int.Parse(p_ProjectTextBox.Tag.ToString()) != 0)
            {
                int projectID = 0;
                int.TryParse(p_ProjectTextBox.Tag.ToString(),out projectID);
                _pdc.GetProjectNumber(projectID, lo =>
                {
                    if (lo.IsComplete)
                    {
                        if (lo.Value != null)
                        {
                            p_ProjectTextBox.Text = lo.Value ?? OtherStrings.NaNProjectNumber; ;
                        }
                    }
                }, null);
            }
            //付款方式
            ComboBox PayableWayComboBox = (ComboBox)PayableInfoDataForm.FindNameInContent("PayableWayComboBox");
            PayableWayComboBox.ItemsSource = DictionaryModel.Instance.PaymentType;
            tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("AccountPayableWay");
            tempBinding.Mode = BindingMode.TwoWay;
            PayableWayComboBox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);
            //付款类型
            ComboBox PayableTypeComboBox = (ComboBox)PayableInfoDataForm.FindNameInContent("PayableTypeComboBox");
            PayableTypeComboBox.ItemsSource = DictionaryModel.Instance.HasPayableType;
            tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("AccountPayableType");
            tempBinding.Mode = BindingMode.TwoWay;
            PayableTypeComboBox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);
        }
        
        #region 操作详细信息方法
        /// <summary>
        /// 删除信息
        /// </summary>
        /// <param name="currentFB"></param>
        private void DeleteDetailInfoData()
        {
            MessageBoxResult result = MessageBox.Show(string.Format(PageStrings.ContractPage_DeleteingReceiveableItem, (ReceiveableDataForm.CurrentItem as Contract_Receiveable).Title), OtherStrings.MessageBox_Title, MessageBoxButton.OKCancel);
            if (result == MessageBoxResult.OK)
            {
                Contract_Receiveable detailInfo = (ReceiveableDataForm.CurrentItem as Contract_Receiveable);
                myBusyIndicator.IsBusy = true;
                string[] tempstrs = new string[1];
                tempstrs[0] = detailInfo.ContractID.ToString();
                _cdc.HasSameConditionsItem("ContractDetailInfo", tempstrs, null, c =>
                {
                    if (c.Value == 1)
                    {
                        myBusyIndicator.IsBusy = false;
                        MessageBox.Show(PageStrings.ContractPage_ReceiveableInUse, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                    }
                    else
                    {
                        _cdc.Contract_Receiveables.Remove(detailInfo);
                        this._cdc.SubmitChanges(DetailInfoDeleteCallback, null);
                    }
                }, null);

            }
        }

        /// <summary>
        /// 提交返回操作
        /// </summary>
        /// <param name="submitOperation"></param>
        private void DetailInfoSubmitCallback(SubmitOperation submitOperation)
        {
            myBusyIndicator.IsBusy = false;
            if (submitOperation != null)
            {
                if (submitOperation.IsComplete)
                {
                    if (submitOperation.HasError)
                    {
                        MessageBox.Show(submitOperation.Error.Message, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                    }
                    else
                    {
                        MessageBox.Show(PageStrings.ContractPage_SaveDetailInfoCompleted, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                        SetPageData();
                        SetToobar();
                    }
                }
            }
        }

        /// <summary>
        /// 删除返回操作
        /// </summary>
        /// <param name="submitOperation"></param>
        private void DetailInfoDeleteCallback(SubmitOperation submitOperation)
        {
            if (submitOperation != null)
            {
                if (submitOperation.IsComplete)
                {
                    if (submitOperation.HasError)
                    {
                        ErrorWindow.CreateNew(submitOperation.Error.Message);
                    }
                    else
                    {
                        MessageBox.Show(PageStrings.ContractPage_DeleteReceiveableSuccess, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                        ReceiveableInfoGrid.SelectedIndex = -1;
                        SetPageData();
                        SetToobar();
                    }
                }
                else if (submitOperation.HasError)
                {
                    ErrorWindow.CreateNew(submitOperation.Error.Message);
                }
            }
        }


        /// <summary>
        /// 保存应收信息
        /// </summary>
        /// <param name="currentCCD"></param>
        private void DetailInfoSaveData(Contract_Receiveable currentCCD)
        {
            currentCCD.ChangeUserID = WebContext.Current.User.UserID;
            if ((ReceiveableDataForm.CurrentItem as Contract_Receiveable).ReceiveableID == 0)
            {
                //新增基本信息
                (ReceiveableDataForm.CurrentItem as Contract_Receiveable).CreateTime = DateTime.Now;
                (ReceiveableDataForm.CurrentItem as Contract_Receiveable).CreateUserID = WebContext.Current.User.UserID;
                if (ReceiveableDataForm.ValidateItem())
                {
                    _cdc.Contract_Receiveables.Add(ReceiveableDataForm.CurrentItem as Contract_Receiveable); 
                }
            }
            else
            {
                myBusyIndicator.IsBusy = false;
            }
            if (ReceiveableDataForm.ValidateItem())
            {
                this.ReceiveableDataForm.CommitEdit();
                _cdc .SubmitChanges(c =>
                {
                    if (c.IsComplete)
                    {
                        myBusyIndicator.IsBusy = false;
                        MessageBox.Show(PageStrings.FinancePage_SaveReceiveableInfoSuccess, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                        myToolbar.DeleteButton.IsEnabled = true;
                        myFileBox.Visibility = Visibility.Visible;
                        //myFileBox.Directory = Path.Combine(this._modulePath, (PayableInfoDataForm.CurrentItem as Contract_Payable).PayableID.ToString());
                        //保存按钮、取消、禁用
                        myToolbar.SaveButton.IsEnabled = false;
                        myToolbar.CancelButton.IsEnabled = false;
                        //新建、修改、
                        myToolbar.CreateButton.IsEnabled = true;
                        myToolbar.ModifyButton.IsEnabled = true;
                    }
                    else if (c.HasError)
                    {
                        myBusyIndicator.IsBusy = false;
                        ErrorWindow.CreateNew(c.Error.InnerException);
                    }
                }, null);
            }
        }

        #endregion   

        #region 操作基本信息方法
        
        /// <summary>
        /// 删除信息
        /// </summary>
        /// <param name="currentFB"></param>
        private void DeleteBaseInfoData()
        {
            MessageBoxResult result = MessageBox.Show(string.Format(PageStrings.ContractPage_DeleteingItem, (BaseInfoDataForm.CurrentItem as Contract_BaseInfo).Name), OtherStrings.MessageBox_Title, MessageBoxButton.OKCancel);
             if (result == MessageBoxResult.OK)
             {
                 Contract_BaseInfo cc = (BaseInfoDataForm.CurrentItem as Contract_BaseInfo);
                 if (!cc.Status.Equals(DataConfigModel.Instance.ContractStatus["Latent"]))
                 {
                     MessageBox.Show(PageStrings.ContractPage_BaseInfoNotLatent, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                 }
                 else
                 {
                     myBusyIndicator.IsBusy = true;
                     string[] tempstrs = new string[1];
                     tempstrs[0] = cc.ContractID.ToString();
                     _proceduredc.DeleteProcedure("Contract_BaseInfo",cc.ContractID," and ContractID="+cc.ContractID,lo=>{
                         if (lo.IsComplete)
                         {
                             if (lo.Value)
                             {
                                 myBusyIndicator.IsBusy = false;
                                 BaseInfoDataForm.CurrentItem = null;
                                 SetPageData();
                                 SetToobar();
                                 MessageBox.Show(string.Format(PageStrings.ContractPage_DeleteSuccess, cc.Name));
                                 _cdc.Contract_BaseInfos.Remove(cc);
                             }
                             else
                             {
                                 MessageBox.Show(PageStrings.ContractPage_PayableInUse);
                             }
                         }
                     },null);
                 }
             }
        }

        /// <summary>
        /// 提交返回操作
        /// </summary>
        /// <param name="submitOperation"></param>
        private void BaseInfoSubmitCallback(SubmitOperation submitOperation)
        {
            myBusyIndicator.IsBusy = false;
            if (submitOperation != null)
            {
                if (submitOperation.IsComplete)
                {
                    if (submitOperation.HasError)
                    {
                        MessageBox.Show(submitOperation.Error.Message, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                    }
                    else
                    {
                        MessageBox.Show(PageStrings.ContractPage_SaveCompleted, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                        _contractID = ((Contract_BaseInfo)BaseInfoDataForm.CurrentItem).ContractID;
                        _tempContractID = ((Contract_BaseInfo)BaseInfoDataForm.CurrentItem).ContractID;
                        //判断合同序列号是否存在
                        //如果不存在及合同为活动状态，调用生成编号存储过程
                        if (((Contract_BaseInfo)BaseInfoDataForm.CurrentItem).SequenceNumber == null
                            && ((Contract_BaseInfo)BaseInfoDataForm.CurrentItem).Status == DataConfigModel.Instance.ContractStatus["Activity"])
                        {
                            _cdc.CreateContractNumber(_contractID,
                                c =>
                                {
                                    if (c.Value)
                                    {
                                        //获得合同编号填入窗口title
                                        _cdc.GetContractNumber(_contractID,
                                            s =>
                                            {
                                                Title = s.Value;
                                            }, null);
                                    }
                                }, null);
                        }
                        SetPageData();
                        SetToobar();
                        myFileBox.IsEnabled = true;
                    }
                }
            }
        }

        /// <summary>
        /// 保存基本信息
        /// </summary>
        /// <param name="currentcb"></param>
        private void BaseInfoSaveData(Contract_BaseInfo currentcb)
        {
            try
            {
                this.BaseInfoDataForm.CommitEdit();
                if (currentcb.ContractID == -1)
                {
                    //生成基本代码
                    currentcb.CreateTime = DateTime.Now;
                    //currentcb.isDelete = false;
                    this._cdc.Contract_BaseInfos.Add(currentcb);
                    this._cdc.SubmitChanges(BaseInfoSubmitCallback, null);
                }
                else
                {
                    //修改基本信息
                    this._cdc.SubmitChanges(BaseInfoSubmitCallback, null);
                }
            }
            catch (Exception ex)
            {
                this.BaseInfoDataForm.CancelEdit();
                ErrorWindow.CreateNew(ex.InnerException.ToString());
            }
        }
        #endregion      

        #region 操作应付信息方法
        /// <summary>
        /// 保存应付款信息
        /// </summary>
        /// <param name="currentCCD"></param>
        private void PayableInfoSaveData(Contract_Payable currentCP)
        {
            if ((PayableInfoDataForm.CurrentItem as Contract_Payable).PayableID == 0)
            {
                //新增基本信息
                (PayableInfoDataForm.CurrentItem as Contract_Payable).CreateTime = DateTime.Now;
                (PayableInfoDataForm.CurrentItem as Contract_Payable).CreateUserID = WebContext.Current.User.UserID;
                if (PayableInfoDataForm.ValidateItem())
                {
                    _cdc.Contract_Payables.Add(PayableInfoDataForm.CurrentItem as Contract_Payable);
                }
            }
            else
            {
                myBusyIndicator.IsBusy = false;
            }
            if (PayableInfoDataForm.ValidateItem())
            {
                this.PayableInfoDataForm.CommitEdit();
                _cdc.SubmitChanges(c =>
                {
                    if (c.IsComplete)
                    {
                        myBusyIndicator.IsBusy = false;
                        MessageBox.Show(PageStrings.FinancePage_SavePayableInfoSuccess, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                        myToolbar.DeleteButton.IsEnabled = true;
                        myFileBox.Visibility = Visibility.Visible;
                        //myFileBox.Directory = Path.Combine(this._modulePath, (PayableInfoDataForm.CurrentItem as Contract_Payable).PayableID.ToString());
                        //保存按钮、取消、禁用
                        myToolbar.SaveButton.IsEnabled = false;
                        myToolbar.CancelButton.IsEnabled = false;
                        //新建、修改、
                        myToolbar.CreateButton.IsEnabled = true;
                        myToolbar.ModifyButton.IsEnabled = true;
                    }
                    else if (c.HasError)
                    {
                        myBusyIndicator.IsBusy = false;
                        ErrorWindow.CreateNew(c.Error.InnerException);
                    }
                }, null);
            }
        }
        
        /// <summary>
        /// 应付款信息删除
        /// </summary>
        /// <param name="currentCCD"></param>
        private void DeletePayableInfoData() 
        {
            if ((PayableInfoDataForm.CurrentItem as Contract_Payable) != null)
            {
                Contract_Payable selectItem = PayableInfoDataForm.CurrentItem as Contract_Payable;
                MessageBoxResult result = MessageBox.Show(string.Format(PageStrings.FinancePayable_DeleteingItem, selectItem.Title), OtherStrings.MessageBox_Title, MessageBoxButton.OKCancel);
                if (result == MessageBoxResult.OK)
                {
                    _proceduredc.DeleteProcedure("Contract_Payable", selectItem.PayableID, " and PayableID=" + selectItem.PayableID, lo =>
                    {
                        if (lo.IsComplete)
                        {
                            if (lo.Value)
                            {
                                MessageBox.Show(PageStrings.ContractPage_DeletePayableSuccess);
                                _contracrPayableInfoList.Remove(_contracrPayableInfoList.SingleOrDefault(it => it.PayableID == selectItem.PayableID));
                            }
                            else
                            {
                                MessageBox.Show(PageStrings.ContractPage_PayableInUse);
                            }
                        }
                    },null);
                }
            }
        }
        #endregion   

        private void ProjectGrid_LoadingRow(object sender, DataGridRowEventArgs e)
        {
            ProjectGrid.Columns[0].Visibility = MenuVisibility;
            ProjectGrid.Columns[1].Visibility = MenuVisibility;
            //HyperlinkButton ProjectHyperLink = ProjectGrid.Columns[3].GetCellContent(e.Row).FindName("ProjectHyperLink") as HyperlinkButton;
            //if (ProjectHyperLink != null)
            //{
            //    if (MenuVisibility == System.Windows.Visibility.Collapsed)
            //    {
            //        ProjectHyperLink.Click -= ProjectHyperLink_Click;
            //    }
            //}
        }
        #endregion      

        private void ModifyInstitutionButton_Click(object sender, RoutedEventArgs e)
        {
            InstitutionSelectedItem();
        }

        private void InstitutionSelectedItem()
        {
            string[] idArray = new string[] { };
            TextBox text = (TextBox)BaseInfoDataForm.FindNameInContent("InstitutionTextBox");
            bool isMultiSelect = true;
            if (text != null && text.Tag != null)
            {
                idArray = text.Tag.ToString().Split(',');
            }
            ListBoxWithCheckBoxWindow lbcbInstitution = new ListBoxWithCheckBoxWindow(WindowSourceType.institution, idArray, true, isMultiSelect);
            lbcbInstitution.Unloaded += lbcbInstitution_Unloaded;
            lbcbInstitution.Show();
        }

        void lbcbInstitution_Unloaded(object sender, RoutedEventArgs e)
        {
            ListBoxWithCheckBoxWindow lbcb = sender as ListBoxWithCheckBoxWindow;
            List<object> list = lbcb.ReturnList;
            Contract_BaseInfo tempcb = BaseInfoDataForm.CurrentItem as Contract_BaseInfo;
            TextBox text = (TextBox)BaseInfoDataForm.FindNameInContent("InstitutionTextBox");
            
            if (text != null && list.Count > 0)
            {
                tempcb.InstitutionID = string.Empty;
                text.Text = string.Empty;
                foreach (spGetSys_InstitutionByCondition_Result result in list)
                {
                    int index = list.IndexOf(result);
                    if (index < list.Count - 1)
                    {
                        tempcb.InstitutionID += result.InstitutionID + ",";
                        text.Text += result.Name + "，";
                    }
                    else
                    {
                        tempcb.InstitutionID += result.InstitutionID;
                        text.Text += result.Name;
                    }
                }
            }
        }

        private void HasReceivedGrid_LoadingRow(object sender, DataGridRowEventArgs e)
        {
            Fina_HasReceived fh = e.Row.DataContext as Fina_HasReceived;
            TextBlock projectNum = this.HasReceivedGrid.Columns[2].GetCellContent(e.Row).FindName("ProjectNum") as TextBlock;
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

        private void HasPayableDataGrid_LoadingRow(object sender, DataGridRowEventArgs e)
        {
            Fina_HasPayable fh = e.Row.DataContext as Fina_HasPayable;
            TextBlock projectNum = this.HasPayableDataGrid.Columns[2].GetCellContent(e.Row).FindName("ProjectNum") as TextBlock;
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
