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

namespace SageLightApplication.Views.CustomerManagement
{
    public partial class ContractPage : Page
    {
        private string _moduleID = string.Empty;
        private string _modulePath = string.Empty;
        private bool _allowOpen = false;
        private CustomerDomainContext _cdc = new CustomerDomainContext();
        private FinanceDomainContext _financeContext = new FinanceDomainContext();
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

        #region 初始化页面
        public ContractPage()
        {
            InitializeComponent();
            myToolbar.ToolbarAction += new Controls.Toolbar.ToolbarClick(myToolbar_ToolbarAction);
           
            _initialized = true;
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

                if (this.NavigationContext.QueryString.ContainsKey("ContractID"))
                {
                    int.TryParse(this.NavigationContext.QueryString["ContractID"], out _contractID);
                    int.TryParse(this.NavigationContext.QueryString["ContractID"],out _tempContractID);
                }
            }
        }

        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            SetToobar();
            SetFileBox();
            SetPageData();

            if (_contractID == -1)
            {
                myToolbar_ToolbarAction(myToolbar, new ToolbarEventArgs(Constants.ToolbarAction.Create, string.Empty));
            }
            this.myToolbar.BBSButton.Visibility = Visibility.Collapsed;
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
        //合同应付DataGrid加载
        private void PayableInfoGrid_Loaded(object sender, RoutedEventArgs e)
        {
            LoadOperation<Contract_Payable> lo = _financeContext.Load(_financeContext.GetContract_PayableInfoByIDQuery(_tempContractID));
            lo.Completed += new EventHandler(ContractPayableQuery_Completed);
        }
        #endregion

        #region 设置页面内容
        /// <summary>
        /// 控制菜单控件
        /// </summary>
        private void SetToobar()
        {
            switch (_NowTab)
            {
                case "BaseInfoTabItem":
                    SetToobarInBaseInfo();
                    break;
                case "ReceiveableInfoTabItem":
                    SetToobarInDetailInfo();
                    break;
                case "PayableInfoTabItem":
                    SetToobarInPayableInfo();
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
            }
        }

        #region 当TAB在基本信息时
        private void SetToobarInBaseInfo()
        {
            myToolbar.CreateButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.ModifyButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.DeleteButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.SaveButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.CancelButton.Visibility = System.Windows.Visibility.Visible;
            bool[] _userPermissions = GetUserPermission.GetModulePermission(_moduleID + "001");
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

            //隐藏操作按钮
            myToolbar.PrintButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.ExportButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.BackButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.GotoButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.StartButton.Visibility = System.Windows.Visibility.Collapsed;
            //初始化操作按钮状态
            SetButtonStatus();
        }

        /// <summary>
        /// 初始化操作按钮状态
        /// </summary>
        private void SetButtonStatusInBaseInfo()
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

        #region 当TAB在收款信息时
        private void SetToobarInDetailInfo()
        {
            myToolbar.CreateButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.ModifyButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.DeleteButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.SaveButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.CancelButton.Visibility = System.Windows.Visibility.Visible;
            bool[] _userPermissions = GetUserPermission.GetModulePermission(_moduleID + "002");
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

            //隐藏操作按钮
            myToolbar.PrintButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.ExportButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.BackButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.GotoButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.StartButton.Visibility = System.Windows.Visibility.Collapsed;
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
            if (_userPermissions[1])
            {
                //有新增权限
                myToolbar.CreateButton.Visibility = System.Windows.Visibility.Visible;
                myToolbar.SaveButton.Visibility = System.Windows.Visibility.Visible;
                myToolbar.BackButton.Visibility = Visibility.Visible;
                myToolbar.SaveButton.Visibility = Visibility.Visible;
                myToolbar.ModifyButton.Visibility = Visibility.Visible;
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
                myToolbar.DeleteButton.Visibility = System.Windows.Visibility.Collapsed;
            }
            if (!_userPermissions[1] && !_userPermissions[2])
            {
                myToolbar.CancelButton.Visibility = System.Windows.Visibility.Collapsed;
            }

            //隐藏操作按钮
            myToolbar.PrintButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.ExportButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.RefreshButton.Visibility = Visibility.Visible;
            myToolbar.BackButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.GotoButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.StartButton.Visibility = System.Windows.Visibility.Collapsed;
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
                List<int> contractIDs = new List<int>();
                contractIDs.Add(_contractID);
                var query = this._cdc.Load(_cdc.GetContractBaseInfoByContractIDQuery(contractIDs));
                query.Completed += new EventHandler(Query_Completed);

                var query1 = this._cdc.Load(_cdc.GetContractDetailInfoByContractIDQuery(contractIDs));
                query1.Completed += new EventHandler(DetailInfoQuery_Completed);

                var query2= _financeContext.Load(_financeContext.GetContract_PayableInfoByIDQuery(_contractID));
                query2.Completed += new EventHandler(ContractPayableQuery_Completed);
                myBusyIndicator.IsBusy = true;
            }
        }

        /// <summary>
        /// 设置数据
        /// </summary>
        private void SetBaseInfoDataFieldData()
        {
            //设置文件控件初始路径
            SetFileBoxPath();
            Binding tempBinding;

            //状态
            ComboBox typeCustStatus = (ComboBox)BaseInfoDataForm.FindNameInContent("statusComboBox");
            typeCustStatus.ItemsSource = DictionaryModel.Instance.ContractStatus;
            tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("Status");
            tempBinding.Mode = BindingMode.TwoWay;
            typeCustStatus.SetBinding(ComboBox.SelectedValueProperty, tempBinding);

            //机构
            ComboBox institutionComboBox = (ComboBox)BaseInfoDataForm.FindNameInContent("InstitutionComboBox");
            institutionComboBox.ItemsSource = CommonDataModel.Instance.Institution;
            tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("InstitutionID");
            tempBinding.Mode = BindingMode.TwoWay;
            institutionComboBox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);

            //渠道
            ComboBox channelComboBox = (ComboBox)BaseInfoDataForm.FindNameInContent("ChannelComboBox");
            channelComboBox.ItemsSource = CommonDataModel.Instance.Channel;
            tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("ChannelID");
            tempBinding.Mode = BindingMode.TwoWay;
            channelComboBox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);
        }

        private void SetDetailInfoDataFieldData()
        {
            //设置文件控件初始路径
            Contract_Receiveable tempppc = (Contract_Receiveable)ReceiveableDataForm.CurrentItem;
            SetFileBoxPath(tempppc.ContractID);

            Binding tempBinding;
            ////收款方式
            //ComboBox PayableTypeComboBox = (ComboBox)this.ReceiveableDataForm.FindNameInContent("ReceiveableTypeComboBox");
            //PayableTypeComboBox.ItemsSource = DictionaryModel.Instance.PaymentType;
            //tempBinding = new Binding();
            //tempBinding.Path = new PropertyPath("ReceiveableType");
            //tempBinding.Mode = BindingMode.TwoWay;
            //PayableTypeComboBox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);

            //收款类型
            ComboBox PayableTypeComboBox = (ComboBox)ReceiveableDataForm.FindNameInContent("ReceiveableTypeComboBox");
            PayableTypeComboBox.ItemsSource = DictionaryModel.Instance.PaymentType;
            tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("ReceiveableType");
            tempBinding.Mode = BindingMode.TwoWay;
            PayableTypeComboBox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);
            //收款机构
            ComboBox institutionComBox = (ComboBox)ReceiveableDataForm.FindNameInContent("InstitutionComboBox");
            institutionComBox.ItemsSource = CommonDataModel.Instance.Institution;
            tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("InstitutionID");
            tempBinding.Mode = BindingMode.TwoWay;
            institutionComBox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);
            //项目编号
            LoadOperation<viewProjectInfo> load = _financeContext.Load(_financeContext.Get_ProjectNumberByContractIDQuery(_contractID));
            load.Completed += (s, ev) =>
            {
                IEnumerator<viewProjectInfo> ie = load.Entities.GetEnumerator();
                if (load.Entities.Count() > 0)
                {
                    while (ie.MoveNext())
                    {
                        _viewProjectList.Add(ie.Current);
                    }
                    ComboBox ProjectComboBox = (ComboBox)ReceiveableDataForm.FindNameInContent("ProjectComboBox");
                    ProjectComboBox.ItemsSource = _viewProjectList;
                    tempBinding = new Binding();
                    tempBinding.Path = new PropertyPath("ProjectID");
                    tempBinding.Mode = BindingMode.TwoWay;
                    ProjectComboBox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);
                }
            };
        }

        #endregion

        #region 页面事件响应
        //DataGrid数据行加载
        private void PayableInfoGrid_LoadingRow(object sender, DataGridRowEventArgs e)
        {
            //金额列右对齐
            this.PayableInfoGrid.Columns[2].GetCellContent(e.Row).HorizontalAlignment = HorizontalAlignment.Right;
        }

        private void ReceivedGrid_LoadingRow(object sender, DataGridRowEventArgs e)
        {
            //金额列右对齐
            this.ReceiveableInfoGrid.Columns[2].GetCellContent(e.Row).HorizontalAlignment = HorizontalAlignment.Right;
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
            }
        }

        /// <summary>
        /// 选择了详细信息变动的一项
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void DetailInfoGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_NowTab == "ReceiveableInfoTabItem")
            {
                if (_contractReceiveableInfoList.Count > 0)
                {
                    if (WebContext.Current.User.UserID != (ReceiveableInfoGrid.SelectedItem as Contract_Receiveable).CreateUserID)
                    {
                        this.myToolbar.DeleteButton.Visibility = Visibility.Collapsed;
                        this.myToolbar.ModifyButton.Visibility = Visibility.Collapsed;
                    }
                    else
                    {
                        this.myToolbar.DeleteButton.Visibility = Visibility.Visible;
                        this.myToolbar.ModifyButton.Visibility = Visibility.Visible;
                    }
                }
            }
            ReceiveableDataForm.CancelEdit();
            SetButtonStatus();
            DataGrid tempdg = (DataGrid)sender;
            ReceiveableDataForm.CurrentItem = tempdg.SelectedItem;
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
            }
        }
        /// <summary>
        //如果当前用户是应付信息创建者，则显示删除和修改
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void PayableInfoGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_contracrPayableInfoList.Count > 0)
            {
                if (WebContext.Current.User.UserID != (PayableInfoGrid.SelectedItem as Contract_Payable).CreateUserID)
                {
                    this.myToolbar.DeleteButton.Visibility = Visibility.Collapsed;
                    this.myToolbar.ModifyButton.Visibility = Visibility.Collapsed;
                }
                else
                {
                    this.myToolbar.DeleteButton.Visibility = Visibility.Visible;
                    this.myToolbar.ModifyButton.Visibility = Visibility.Visible;
                }
            }
            PayableInfoDataForm.CancelEdit();
            SetButtonStatus();
            DataGrid tempdg = (DataGrid)sender;
            PayableInfoDataForm.CurrentItem = tempdg.SelectedItem;
        }
       
        #region 当TAB在基本信息时
        private void ToolBarInBaseInf(object sender, ToolbarEventArgs e)
        {
            if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Create)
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
                if (this.NavigationService.CanGoBack)
                {
                    this.NavigationService.GoBack();
                }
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

        private void ModifyMutiItem(string items ,List<Cust_Organization> allItems, RoutedEventHandler callBack)
        {
            MultiSelectWindow userMSW;
            if (!string.IsNullOrEmpty(items))
            {
                string[] ids = items.Split(',');
                object[] idsint = StringArrayToIntArray(ids);
                userMSW = new MultiSelectWindow(idsint, allItems, Constants.MultiSelectItemType.Customers);
            }
            else
            {
                userMSW = new MultiSelectWindow(allItems, Constants.MultiSelectItemType.Customers);
            }

            userMSW.Unloaded += callBack;

            userMSW.Show();
        }

        private void MultiWin_ChangePageIndexEvent(Object sender, SageLightApplication.Windows.ChangeIndexEventArgs e)
        {
            if (e.IsInitialize)
            {
                _cdc.GetCust_OrganizationByPageIndex(_pageSize, e.PageIndex, s =>
                {
                    if (!s.HasError)
                    {
                        foreach (Cust_Organization cust in s.Value)
                        {
                            MultiSelectItemStatus status = new MultiSelectItemStatus();
                            status.ID = cust.CustID;
                            status.Name = cust.Name;
                            status.IsSelected = false;
                            (sender as MultiSelectWindow).ItemStatusList.Add(status);
                        }
                        (sender as MultiSelectWindow).ContentSingleListBox.ItemsSource = (sender as MultiSelectWindow).ItemStatusList;
                        (sender as MultiSelectWindow).UserAutoCompleteBox.ItemsSource = (sender as MultiSelectWindow).ItemStatusList;
                    }

                }, null);
            } 
        }

        private void MultiWin_Unloaded(Object sender, RoutedEventArgs e)
        {
            Contract_BaseInfo tempcb = BaseInfoDataForm.CurrentItem as Contract_BaseInfo;
            TextBox custBox = (TextBox)BaseInfoDataForm.FindNameInContent("CustomerTextBox");
            if (_isServiceTarget && (sender as MultiSelectWindow).SelectedSingleItem != null)
            {
                tempcb.ServiceOrganization = ((sender as MultiSelectWindow).SelectedSingleItem as MultiSelectItemStatus).ID.ToString();
            }
            else if ((sender as MultiSelectWindow).SelectedSingleItem != null)
            {
                tempcb.Customers = ((sender as MultiSelectWindow).SelectedSingleItem as MultiSelectItemStatus).ID.ToString();
            }
            if (custBox != null)
            {
                custBox.Text = ((sender as MultiSelectWindow).SelectedSingleItem as MultiSelectItemStatus).Name;
            }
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
            //Contract_BaseInfo tempcb = BaseInfoDataForm.CurrentItem as Contract_BaseInfo;
            //ModifyMutiItem(tempcb.ServiceOrganization, CommonDataModel.Instance.Services.ToList(),
            //    (s, te) =>
            //    {
            //        MultiSelectWindow tempmsw = s as MultiSelectWindow;
            //        if (tempmsw.DialogResult == true)
            //        {
            //            tempcb.ServiceOrganization = tempmsw.ItemsToString(tempmsw.ItemStatusList);
            //        }
            //    });
            _isServiceTarget = true;
            SelectedSingleItem();
        }

        private void SelectedSingleItem()
        {
            _cdc.GetCust_OrganizationByPageSize(_pageSize, s =>
            {
                if (!s.HasError)
                {
                    MultiSelectWindow multiWin = new MultiSelectWindow(Constants.MultiSelectItemType.SingleForSearch, true, s.Value);
                    multiWin.ChangePageIndexEvent += new MultiSelectWindow.ChangePageIndex(MultiWin_ChangePageIndexEvent);
                    multiWin.Unloaded += new RoutedEventHandler(MultiWin_Unloaded);
                    multiWin.Show();
                }

            }, null);
        }

        private void ModifyCustomersButton_Click(object sender, RoutedEventArgs e)
        {
            //Contract_BaseInfo tempcb = BaseInfoDataForm.CurrentItem as Contract_BaseInfo;
            //ModifyMutiItem(tempcb.Customers, CommonDataModel.Instance.Customer.ToList(),
            //    (s, te) =>
            //    {
            //        MultiSelectWindow tempmsw = s as MultiSelectWindow;
            //            if (tempmsw.DialogResult == true)
            //            {
            //                tempcb.Customers = tempmsw.ItemsToString(tempmsw.ItemStatusList);
            //            }
            //    });
            _isServiceTarget = false;
            SelectedSingleItem();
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
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Back)
            {
                if (this.NavigationService.CanGoBack)
                {
                    this.NavigationService.GoBack();
                }
            }
        }
        #endregion

        #region 当TAB在应付信息时
        private void ToolBarInPayableInfo(object sender, ToolbarEventArgs e)
        {
            if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Create)
            {
                if (_tempContractID != 0)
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
                if (this.NavigationService.CanGoBack)
                {
                    this.NavigationService.GoBack();
                }
            }
        }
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
                        List<Contract_BaseInfo> tempsu;
                        tempsu = result.Entities.ToList();
                        BaseInfoDataForm.CurrentItem = tempsu[0];
                        List<int> idList = new List<int>();
                        if (tempsu[0] != null)
                        {
                            string[] custIDstr = tempsu[0].Customers.Split(',');
                            foreach (string strid in custIDstr)
                            {
                                int id = 0;
                                int.TryParse(strid, out id);
                                idList.Add(id);
                            }                            
                        }
                        //查询客户
                        var query = this._cdc.Load(_cdc.GetCustomerByCustIDQuery(idList));
                        query.Completed += new EventHandler(Query_GetCustomerByCustID);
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
        /// 对收款信息处理
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void DetailInfoQuery_Completed(object sender, EventArgs e)
        {
            try
            {
                LoadOperation<Contract_Receiveable> result = (LoadOperation<Contract_Receiveable>)sender;
                if (result.IsComplete)
                {
                    _contractReceiveableInfoList.Clear();
                    if (result.TotalEntityCount >= 1)
                    {
                        foreach (Contract_Receiveable tempccd in result.Entities.ToList())
                        {
                            _contractReceiveableInfoList.Add(tempccd);
                        }
                      
                    }
                    this.ReceiveableInfoGrid.ItemsSource = _contractReceiveableInfoList;
                    this.ReceiveableInfoGrid.SelectedIndex = 0;
                }
                else
                {
                    _contractReceiveableInfoList.Clear();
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
            //付款机构
            ComboBox institutionComBox = (ComboBox)PayableInfoDataForm.FindNameInContent("InstitutionComboBox");
            institutionComBox.ItemsSource = CommonDataModel.Instance.Institution;
            tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("InstitutionID");
            tempBinding.Mode = BindingMode.TwoWay;
            institutionComBox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);
            //项目编号
            LoadOperation<viewProjectInfo> load = _financeContext.Load(_financeContext.Get_ProjectNumberByContractIDQuery(_contractID));
            load.Completed += (s, ev) =>
            {
                IEnumerator<viewProjectInfo> ie = load.Entities.GetEnumerator();
                if (load.Entities.Count() > 0)
                {
                    while (ie.MoveNext())
                    {
                        _viewProjectList.Add(ie.Current);
                    }
                    ComboBox ProjectComboBox = (ComboBox)PayableInfoDataForm.FindNameInContent("ProjectComboBox");
                    ProjectComboBox.ItemsSource = _viewProjectList;
                    tempBinding = new Binding();
                    tempBinding.Path = new PropertyPath("ProjectID");
                    tempBinding.Mode = BindingMode.TwoWay;
                    ProjectComboBox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);
                }
            };

        }

        //合同应付信息处理
        private void ContractPayableQuery_Completed(object sender, EventArgs e)
        {

            LoadOperation<Contract_Payable> result = (LoadOperation<Contract_Payable>)sender;
            if (result.IsComplete)
            {
                _contracrPayableInfoList.Clear();
                if (result.TotalEntityCount >= 1)
                {
                    foreach (Contract_Payable real in result.Entities.ToList())
                    {
                        _contracrPayableInfoList.Add(real);
                    }
                    PayableInfoGrid.ItemsSource = _contracrPayableInfoList;
                    PayableInfoGrid.SelectedIndex = 0;
                }
            }
            else 
            {
                _contracrPayableInfoList.Clear();
            }
        }    

        #region 操作详细信息方法
        /// <summary>
        /// 删除信息
        /// </summary>
        /// <param name="currentFB"></param>
        private void DeleteDetailInfoData()
        {
            MessageBoxResult result = MessageBox.Show(string.Format(PageStrings.ContractPage_DeleteingDetailInfoItem, (ReceiveableDataForm.CurrentItem as Contract_Receiveable).Title), OtherStrings.MessageBox_Title, MessageBoxButton.OKCancel);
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
                        MessageBox.Show(PageStrings.ContractPage_DetailInfoInUse, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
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
                        MessageBox.Show(PageStrings.ContractPage_DeleteDetailInfoSuccess, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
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

                     _cdc.HasSameConditionsItem("Contract", tempstrs, null, c =>
                     {
                         if (c.Value == 1)
                         {
                             myBusyIndicator.IsBusy = false;
                             MessageBox.Show(PageStrings.ContractPage_DetailInfoReduplicate, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                         }
                         else
                         {
                             _cdc.Contract_BaseInfos.Remove(cc);
                             _cdc.SubmitChanges(BaseInfoDeleteCallback, null);
                         }
                     }, null);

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
                        MessageBox.Show(PageStrings.ContractPage_DeleteSuccess, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                        BaseInfoDataForm.CurrentItem = null;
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
                    _financeContext.Contract_Payables.Add(PayableInfoDataForm.CurrentItem as Contract_Payable);
                }
            }
            else
            {
                myBusyIndicator.IsBusy = false;
            }
            if (PayableInfoDataForm.ValidateItem())
            {
                this.PayableInfoDataForm.CommitEdit();
                _financeContext.SubmitChanges(c =>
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
                    //调用存储过程删除一个项目,如果成功删除，则从数据集合中移除该项目
                    _financeContext.Contract_Payables.Remove(selectItem);
                    _financeContext.SubmitChanges(c =>
                    {
                        if (c.IsComplete)
                        {
                            _contracrPayableInfoList.Remove(selectItem);
                        }
                    }, null);
                }
            }
        }
        #endregion

        private void PayableInfoGrid_SelectionChanged_1(object sender, SelectionChangedEventArgs e)
        {

        }
     
        #endregion      
    }
}
