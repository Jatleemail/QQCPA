using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using SageLightApplication.Web.Services;
using SageLightApplication.Lib.Helper;
using SageLightApplication.Helpers;
using System.ServiceModel.DomainServices.Client;
using SageLightApplication.Web.Models;
using SageLightApplication.Models;
using SageLightApplication.Assets.Resources;
using System.Windows.Data;
using System.IO;
using System.Collections.ObjectModel;
using System.Collections.Generic;
using SageLightApplication.Controls;
using SageLightApplication.Windows;
using SageLightApplication.Lib.Definitions;
using SageLightApplication.Views.ProjectManagement;
using SageLightApplication.Lib.PopupMenu;
using System.Windows.Input;

namespace SageLightApplication.Views.CustomerManagement
{
    public partial class CustomerWindow : ChildWindow
    {
        private string _moduleID = string.Empty;
        private string _modulePath = string.Empty;
        private bool _allowOpen = false;
        private CustomerDomainContext _cdc = new CustomerDomainContext();
        private ProjectDomainContext _pdc = new ProjectDomainContext();
        private ProcedureDomainContext _proceduredc = new ProcedureDomainContext();
        private SystemDomainContext _sdc = new SystemDomainContext();
        private int _CustID;
        private int _CPID;
        private bool isEditor;
        /// <summary>
        /// 当前客户是否可编辑
        /// </summary>
        public bool IsEditor
        {
            get { return isEditor; }
            set { isEditor = value; }
        }
        private Visibility _menuVisibility = Visibility.Collapsed;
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
        //记录是否初始化完成
        private bool _initialized = false;
        //记录tab在哪个页面
        private string _NowTab = "BaseInfoTabItem";

        //合同列表
        private ObservableCollection<Cust_ContractBaseInfoWithOther> _listInfoView = new ObservableCollection<Cust_ContractBaseInfoWithOther>();
        public ObservableCollection<Cust_ContractBaseInfoWithOther> ListInfoView
        {
            get
            {
                return _listInfoView;
            }
            set
            {
                _listInfoView = value;
            }
        }
        #region 初始化页面
        public CustomerWindow(string moduleID, string name, string path, bool isOpen, int custID, int cpID)
        {
            InitializeComponent();
            myToolbar.ToolbarAction += new Controls.Toolbar.ToolbarClick(myToolbar_ToolbarAction);
            _initialized = true;
            _moduleID = moduleID;
            this.Title = name;
            _modulePath = path;
            _allowOpen = isOpen;
            _CustID = custID;
            _CPID = cpID;
        }

        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            SetToobar();
            SetFileBox();
            SetPageData();
            RolosValidation(string.Empty);
        }
        private void RolosValidation(string module)
        {
            string moduleId = this._moduleID;
            switch (module)
            {
                case "contract":
                    moduleId =  DataConfigModel.Instance.ModuleIDByPage["ContractPage"];;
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
        private void CustDataForm_ContentLoaded(object sender, DataFormContentLoadEventArgs e)
        {
            SetCustDataFieldData();
        }

        private void CPDataForm_ContentLoaded(object sender, DataFormContentLoadEventArgs e)
        {
            SetCPDataFieldData();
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
                    SetToobarInCustInf();
                    break;
                case "CPTabItem":
                    SetToobarInCP();
                    break;
                case "ContractTabItem":
                    SetToobarInContract();
                    break;
            }
        }

        private void SetButtonStatus()
        {
            switch (_NowTab)
            {
                case "BaseInfoTabItem":
                    SetButtonStatusInCustInf();
                    break;
                case "CPTabItem":
                    SetButtonStatusInCP();
                    break;
                case "ContractTabItem":
                    SetButtonStatusInProject();
                    break;
            }
        }

        #region 当TAB在客户信息时
        private void SetToobarInCustInf()
        {
            myToolbar.CreateButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.ModifyButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.DeleteButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.SaveButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.CancelButton.Visibility = System.Windows.Visibility.Visible;
            bool[] _userPermissions = GetUserPermission.GetModulePermission(_moduleID+"001");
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
            myToolbar.BackButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.GotoButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.StartButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.BackButton.Visibility = Visibility.Collapsed;
            myToolbar.BBSButton.Visibility = Visibility.Collapsed;
            //初始化操作按钮状态
            SetButtonStatus();
        }

        /// <summary>
        /// 初始化操作按钮状态
        /// </summary>
        private void SetButtonStatusInCustInf()
        {
            myToolbar.CreateButton.IsEnabled = true;
            myToolbar.ModifyButton.IsEnabled = true;
            myToolbar.SaveButton.IsEnabled = false;
            myToolbar.CancelButton.IsEnabled = false;
            myToolbar.DeleteButton.IsEnabled = false;
            if (this._cdc.HasChanges) myToolbar.CancelButton.IsEnabled = true;
            myBusyIndicator.IsBusy = false;
        }
        #endregion

        #region 当TAB在联系人时
        private void SetToobarInCP()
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
            myToolbar.BackButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.GotoButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.StartButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.BackButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.BBSButton.Visibility = Visibility.Collapsed;
            //初始化操作按钮状态
            SetButtonStatus();
        }

        /// <summary>
        /// 初始化操作按钮状态
        /// </summary>
        private void SetButtonStatusInCP()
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

        #region 当TAB在相关项目时
        private void SetToobarInContract()
        {
            myToolbar.CreateButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.ModifyButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.DeleteButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.SaveButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.CancelButton.Visibility = System.Windows.Visibility.Visible;
            bool[] _userPermissions = GetUserPermission.GetModulePermission(DataConfigModel.Instance.ModuleIDByPage["ContractPage"]);
            if (_userPermissions.Count() > 1 && !_userPermissions[1])
            {
                //无新增权限
                myToolbar.CreateButton.Visibility = System.Windows.Visibility.Collapsed;
                myToolbar.SaveButton.Visibility = System.Windows.Visibility.Collapsed;
            }
            if (_userPermissions.Count() > 2 && !_userPermissions[2])
            {
                //无修改权限
                myToolbar.ModifyButton.Visibility = System.Windows.Visibility.Collapsed;
                myToolbar.SaveButton.Visibility = System.Windows.Visibility.Collapsed;
            }
            if (_userPermissions.Count() > 3 && !_userPermissions[3])
            {
                //无删除权限
                myToolbar.DeleteButton.Visibility = System.Windows.Visibility.Collapsed;
            }
            //else

            if (_userPermissions.Count() > 2 && !_userPermissions[1] && !_userPermissions[2])
            {
                myToolbar.CancelButton.Visibility = System.Windows.Visibility.Collapsed;
            }

            //隐藏操作按钮
            myToolbar.PrintButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.ExportButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.BackButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.GotoButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.StartButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.BackButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.BBSButton.Visibility = Visibility.Collapsed;
            //初始化操作按钮状态
            SetButtonStatus();
        }

        /// <summary>
        /// 初始化操作按钮状态
        /// </summary>
        private void SetButtonStatusInProject()
        {
            myToolbar.CreateButton.IsEnabled = true;
            myToolbar.ModifyButton.IsEnabled = false;
            myToolbar.SaveButton.IsEnabled = false;
            myToolbar.CancelButton.IsEnabled = false;
            myToolbar.DeleteButton.IsEnabled = false;
            if (this._cdc.HasChanges) myToolbar.CancelButton.IsEnabled = true;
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
            if (_CustID != -1)
            {
                List<int> custIDs = new List<int>();
                custIDs.Add(_CustID);
                var query = this._cdc.Load(_cdc.GetCustomerByCustIDQuery(custIDs));
                query.Completed += new EventHandler(Query_Completed);
                setConnectionPerson(custIDs);
                List<string> filters = new List<string>();
                filters.Add("Customers|ServiceOrganization|or:" + _CustID.ToString());
                var query2 = _cdc.GetContract_BaseInfoByCondition(WebContext.Current.User.UserID, true, 0, 0, false, filters);
                query2.Completed += new EventHandler(ContractListQuery_Completed);
                myBusyIndicator.IsBusy = true;
            }
            else
            {
                myToolbar_ToolbarAction(myToolbar, new ToolbarEventArgs(Constants.ToolbarAction.Create, string.Empty));
            }
        }
        void setConnectionPerson(List<int> custIDs)
        {
            var query1 = _cdc.GetConnectionPersonByCustID(custIDs);
            query1.Completed += new EventHandler(CPQuery_Completed);
        }
        /// <summary>
        /// 设置数据
        /// </summary>
        private void SetCustDataFieldData()
        {
            //设置文件控件初始路径
            SetFileBoxPath();
            Binding tempBinding;
            //渠道
            TextBox channelText = (TextBox)this.CustDataForm.FindNameInContent("ChannelTextBox");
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
            //状态
            ComboBox typeCustStatus = (ComboBox)CustDataForm.FindNameInContent("statusComboBox");
            typeCustStatus.ItemsSource = DictionaryModel.Instance.CustomerStates;
            tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("Status");
            tempBinding.Mode = BindingMode.TwoWay;
            typeCustStatus.SetBinding(ComboBox.SelectedValueProperty, tempBinding);

            //组织形式
            ComboBox organizationTypeComboBox = (ComboBox)CustDataForm.FindNameInContent("OrganizationTypeComboBox");
            organizationTypeComboBox.ItemsSource = DictionaryModel.Instance.CustomerOrganizations;
            tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("OrganizationType");
            tempBinding.Mode = BindingMode.TwoWay;
            organizationTypeComboBox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);

            //所属行业
            ComboBox tradeComboBox = (ComboBox)CustDataForm.FindNameInContent("TradeComboBox");
            tradeComboBox.ItemsSource = DictionaryModel.Instance.CustomerIndustrys;
            tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("Trade");
            tempBinding.Mode = BindingMode.TwoWay;
            tradeComboBox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);

            //服务类型
            ComboBox customerTypeComboBox = (ComboBox)CustDataForm.FindNameInContent("CustomerTypeComboBox");
            customerTypeComboBox.ItemsSource = DictionaryModel.Instance.CustomerType;
            tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("CustomerType");
            tempBinding.Mode = BindingMode.TwoWay;
            customerTypeComboBox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);
            
            //客户类型
            ComboBox customerCategoryComboBox = (ComboBox)CustDataForm.FindNameInContent("CustomerCategoryComboBox");
            customerCategoryComboBox.ItemsSource = DictionaryModel.Instance.CustomerCategoryForSearch;
            tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("CustomerCategory");
            tempBinding.Mode = BindingMode.TwoWay;
            customerCategoryComboBox.SetBinding(ComboBox.SelectedValueProperty,tempBinding);
            if (MenuVisibility == System.Windows.Visibility.Collapsed)
            {
                this.myFileBox.DisableAllOperation();
            }
            else
            {
                this.myFileBox.AllowAllOperation();
            }
        }

        private void SetCPDataFieldData()
        {
            //设置文件控件初始路径
            Cust_ConnectionPerson tempppc = (Cust_ConnectionPerson)CPDataForm.CurrentItem;
            SetFileBoxPath(tempppc.ID);

            RadioButton fRadioButton = (RadioButton)CPDataForm.FindNameInContent("ganderFRadioButton");
            RadioButton mRadioButton = (RadioButton)CPDataForm.FindNameInContent("ganderMRadioButton");
            fRadioButton.IsChecked = !(bool)mRadioButton.IsChecked;

            Accordion bAccordion = (Accordion)CPDataForm.FindNameInContent("baseinfoAccordion");
            ((AccordionItem)bAccordion.Items[0]).IsSelected = true;
            ((AccordionItem)bAccordion.Items[1]).IsSelected = true;
        }

        #endregion

        #region 页面事件响应

        /// <summary>
        /// Tab选择改变
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void CustInfoTabControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            TabControl temptc = (TabControl)sender;
            if (temptc != null)
            {
                TabItem nowTabItem = (TabItem)temptc.SelectedItem;
                if (nowTabItem != null && _initialized && !_NowTab.Equals(nowTabItem.Name))
                {
                    if (_CustID >= 0)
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
                            CustDataForm.CancelEdit();
                            CPDataForm.CancelEdit();
                            CPGrid.SelectedIndex = -1;
                            ContractGrid.SelectedIndex = -1;

                            if (_NowTab.Equals("BaseInfoTabItem"))
                            {
                                SetFileBoxPath();
                                RolosValidation(string.Empty);
                            }
                            else if (_NowTab.Equals("ContractTabItem"))
                            {
                                #region 判断当前用户是否有编辑合同的权限
                                RolosValidation("contract");
                                #endregion
                            }
                            else
                            {
                                RolosValidation(string.Empty);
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
        /// 选择了联系人变动的一项
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void CPGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            DataGrid tempdg = (DataGrid)sender;
            myToolbar_ToolbarAction(sender, new ToolbarEventArgs(Constants.ToolbarAction.Cancel, string.Empty));
            CPDataForm.CurrentItem = tempdg.SelectedItem;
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
                    ToolBarInCustInf(sender, e);
                    break;
                case "CPTabItem":
                    ToolBarInCP(sender, e);
                    break;
                case "ContractTabItem":
                    ToolBarInProject(sender, e);
                    break;
            }
        }

        #region 当TAB在客户信息时
        private void ToolBarInCustInf(object sender, ToolbarEventArgs e)
        {
            if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Create)
            {
                Cust_Organization tempco = new Cust_Organization();
                _CustID = -1;
                tempco.CustID = -1;
                tempco.CreateUserID = WebContext.Current.User.UserID;
                this.CustDataForm.CurrentItem = tempco;
                CustDataForm.BeginEdit();
                myToolbar.SaveButton.IsEnabled = true;
                myToolbar.CancelButton.IsEnabled = true;
                myToolbar.CreateButton.IsEnabled = false;
                myToolbar.ModifyButton.IsEnabled = false;
                myToolbar.DeleteButton.IsEnabled = false;
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Modify)
            {
                if (CustDataForm.CurrentItem != null)
                {
                    CustDataForm.BeginEdit();
                    myToolbar.SaveButton.IsEnabled = true;
                    myToolbar.CancelButton.IsEnabled = true;
                    myToolbar.ModifyButton.IsEnabled = false;
                    myToolbar.DeleteButton.IsEnabled = false;
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Save)
            {
                if (CustDataForm.ValidateItem())
                {
                    myBusyIndicator.IsBusy = true;
                    Cust_Organization co = CustDataForm.CurrentItem as Cust_Organization;
                    _cdc.Load(_cdc.GetCust_OrganizationQuery().Where(c => c.Name == co.Name.Trim()),
                        s =>
                        {
                            if (s.Entities.Count() > 0)
                            {
                                MessageBox.Show(PageStrings.CustPage_DupItem);
                            }
                            else
                            {
                                CustSaveData(co);
                            }
                        }, null);

                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Delete)
            {
                if (CustDataForm.CurrentItem != null)
                {
                    MessageBoxResult result = MessageBox.Show(string.Format(PageStrings.CustomerPage_DeleteingItem, (CustDataForm.CurrentItem as Cust_Organization).Name), OtherStrings.MessageBox_Title, MessageBoxButton.OKCancel);
                    if (result == MessageBoxResult.OK)
                    {
                        Cust_Organization so = (CustDataForm.CurrentItem as Cust_Organization);
                        so.Status = DataConfigModel.Instance.CustomerStatus["Abort"];
                        myBusyIndicator.IsBusy = true;
                        this._cdc.SubmitChanges(CustDeleteCallback, null);
                    }
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Cancel)
            {
                CustDataForm.CancelEdit();
                SetButtonStatus();
                myToolbar.CancelButton.IsEnabled = false;
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Refresh)
            {
                myToolbar_ToolbarAction(sender, new ToolbarEventArgs(Constants.ToolbarAction.Cancel, string.Empty));
                _CPID = -2;
                SetPageData();
                SetButtonStatus();
            }
        }

        //点击后弹出合同信息窗口
        private void ContractHyperLink_Click(object sender, RoutedEventArgs e)
        {
            ModifyContractBaseInfoData();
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

        private void ModifyMutiItem(string items ,List<Sys_Dictionary> allItems,RoutedEventHandler callBack)
        {
            MultiSelectWindow userMSW;
            if (!string.IsNullOrEmpty(items))
            {
                string[] ids = items.Split(',');
                object[] idsint = StringArrayToIntArray(ids);
                userMSW = new MultiSelectWindow(idsint, allItems, Constants.MultiSelectItemType.OtherDictionary);
            }
            else
            {
                userMSW = new MultiSelectWindow(allItems, Constants.MultiSelectItemType.OtherDictionary);
            }

            userMSW.Unloaded += callBack;

            userMSW.Show();
        }

        private void ModifyOrganizationButton_Click(object sender, RoutedEventArgs e)
        {
            MultiSelectWindow userMSW;
            Cust_Organization tempCO = CustDataForm.CurrentItem as Cust_Organization;
            string items = tempCO.OrganizationID;
            if (!string.IsNullOrEmpty(items))
            {
                string[] ids = items.Split(',');
                object[] idsint = ids;
                userMSW = new MultiSelectWindow(idsint, Constants.MultiSelectItemType.Organization);
            }
            else
            {
                userMSW = new MultiSelectWindow(Constants.MultiSelectItemType.Organization, false);
            }

            userMSW.Unloaded += (s, te) =>
            {
                MultiSelectWindow tempmsw = s as MultiSelectWindow;
                if (tempmsw.DialogResult == true)
                {
                    tempCO.OrganizationID = tempmsw.ItemsToString(tempmsw.ItemStatusList);
                }
            };

            userMSW.Show();
        }

        private void ModifySalesButton_Click(object sender, RoutedEventArgs e)
        {
            ListBoxWithCheckBoxWindow win;
            Cust_Organization tempSU = CustDataForm.CurrentItem as Cust_Organization;
            if (!string.IsNullOrEmpty(tempSU.Sales))
            {
                string[] ids = tempSU.Sales.Split(',');
                object[] idsint = StringArrayToIntArray(ids);
                win = new ListBoxWithCheckBoxWindow(WindowSourceType.sales, ids, true, false);
            }
            else
            {
                string[] ids = new string[] { };
                win = new ListBoxWithCheckBoxWindow(WindowSourceType.sales, ids, true, false);
            }

            win.Unloaded += (s, te) =>
            {
                ListBoxWithCheckBoxWindow tempmsw = s as ListBoxWithCheckBoxWindow;
                if (tempmsw.DialogResult == true)
                {
                    List<object> list = tempmsw.ReturnList;
                    TextBox text = (TextBox)CustDataForm.FindNameInContent("SalesTextBox");
                    if (text != null && list.Count > 0)
                    {
                        foreach (Sys_User result in list)
                        {
                            tempSU.Sales = result.UserID.ToString();
                            text.Text = result.Name;
                        }
                    }
                }
            };
            win.Show();
        }

        private void ModifyChannelButton_Click(object sender, RoutedEventArgs e)
        {
            ChannelSelectedItem();
        }
        private void ChannelSelectedItem()
        {
            string[] idArray = new string[] { };
            TextBox text = (TextBox)CustDataForm.FindNameInContent("ChannelTextBox");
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
            Cust_Organization tempcb = CustDataForm.CurrentItem as Cust_Organization;
            TextBox text = (TextBox)CustDataForm.FindNameInContent("ChannelTextBox");

            if (text != null && list.Count > 0)
            {
                foreach (spGetCust_ChannelByCondition_Result result in list)
                {
                    tempcb.Channel = result.ChannelID;
                    text.Text = result.Name;
                }
            }
        }
        #endregion

        #endregion

        #region 当TAB在联系人时
        private void ToolBarInCP(object sender, ToolbarEventArgs e)
        {
            if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Create)
            {
                if (_CustID != -1)
                {
                    Cust_ConnectionPerson tempccp = new Cust_ConnectionPerson();
                    tempccp.ID = -1;
                    tempccp.CustID = _CustID;
                    tempccp.CreateUserID = WebContext.Current.User.UserID;
                    tempccp.CreateTime = DateTime.Now;
                    CPDataForm.CurrentItem = tempccp;
                    CPDataForm.BeginEdit();
                    myToolbar.SaveButton.IsEnabled = true;
                    myToolbar.CancelButton.IsEnabled = true;
                    myToolbar.CreateButton.IsEnabled = false;
                    myToolbar.ModifyButton.IsEnabled = false;
                    myToolbar.DeleteButton.IsEnabled = false;
                }
                else
                {
                    MessageBox.Show(PageStrings.CustomerPage_BaseInfoNeedSave, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Modify)
            {
                if (CPDataForm.CurrentItem != null)
                {
                    CPDataForm.BeginEdit();
                    myToolbar.SaveButton.IsEnabled = true;
                    myToolbar.CancelButton.IsEnabled = true;
                    myToolbar.ModifyButton.IsEnabled = false;
                    myToolbar.DeleteButton.IsEnabled = false;
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Save)
            {
                if (CPDataForm.ValidateItem())
                {
                    myBusyIndicator.IsBusy = true;
                    Cust_ConnectionPerson ppc = CPDataForm.CurrentItem as Cust_ConnectionPerson;
                    CPSaveData(ppc);
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Delete)
            {
                if (CPDataForm.CurrentItem != null)
                {
                    MessageBoxResult result = MessageBox.Show(string.Format(PageStrings.CustomerPage_DeleteingCPItem, (CPDataForm.CurrentItem as Cust_ConnectionPerson).Name), OtherStrings.MessageBox_Title, MessageBoxButton.OKCancel);
                    if (result == MessageBoxResult.OK)
                    {
                        Cust_ConnectionPerson cp = (CPDataForm.CurrentItem as Cust_ConnectionPerson);
                        _proceduredc.DeleteProcedure("Cust_ConnectionPerson", cp.ID, "and ID=" + cp.ID);
                        if (_CustID != -1)
                        {
                            List<int> custIDs = new List<int>();
                            custIDs.Add(_CustID);
                            setConnectionPerson(custIDs);
                        }
                    }
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Cancel)
            {
                CPDataForm.CancelEdit();
                SetButtonStatus();
                myToolbar.CancelButton.IsEnabled = false;
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Refresh)
            {
                myToolbar_ToolbarAction(sender, new ToolbarEventArgs(Constants.ToolbarAction.Cancel, string.Empty));
                _CPID = -2;
                SetPageData();
                SetButtonStatus();
            }
        }
        #endregion

        #region 当TAB在相关项目时
        private void ToolBarInProject(object sender, ToolbarEventArgs e)
        {
            if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Create)
            {
                Cust_Organization cust = CustDataForm.CurrentItem as Cust_Organization;
                if (cust != null)
                {
                    ContractWindow cw = new ContractWindow(DataConfigModel.Instance.ModuleIDByPage["ContractPage"], Title.ToString(), _modulePath, _allowOpen, -1,cust.CustID,cust.Channel??0,cust.Sales);
                    cw.Unloaded += cw_Unloaded;
                    cw.Show();
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Modify)
            {
                ModifyContractBaseInfoData();
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Save)
            {
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Delete)
            {
                if (ContractGrid.SelectedItem != null)
                {
                    DeleteContractBaseInfoData();
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Cancel)
            {
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Refresh)
            {
                myToolbar_ToolbarAction(sender, new ToolbarEventArgs(Constants.ToolbarAction.Cancel, string.Empty));
                _CPID = -2;
                SetPageData();
                SetButtonStatus();
            }
        }

        void cw_Unloaded(object sender, RoutedEventArgs e)
        {
            
        }

        //显示指定项目的详细信息
        private void ProjectHyperLink_Click(object sender, RoutedEventArgs e)
        {
            string pmid = DataConfigModel.Instance.ModuleIDByPage["ProjectInfoPage"];
            if (SystemMenu.AllSystemModule.Any(c => c.ModuleID.Equals(pmid)))
            {
                Sys_Module tempsm = SystemMenu.AllSystemModule.First(c => c.ModuleID.Equals(pmid));
                string strUri = string.Format("/Views/ProjectManagement/ProjectInfoPage.xaml" + "?ID={0}&Name={1}&Path={2}&Open={3}&ProjectID={4}", tempsm.ModuleID, tempsm.ModuleName, tempsm.FilePath, tempsm.isRemoteOpen, (sender as HyperlinkButton).Tag.ToString());
                //this.NavigationService.Navigate(new Uri((strUri), UriKind.Relative));
            }
        }

        private void ProjectFlowControl_Loaded(object sender, RoutedEventArgs e)
        {
            string projectguid = (sender as ProjectFlowControl).Tag.ToString();
            (sender as ProjectFlowControl).TransationGUID = projectguid;
        }

        private void RowReportDataGrid_Loaded(object sender, RoutedEventArgs e)
        {
            if ((sender as DataGrid).Tag != null)
            {
                int projectid = (int)(sender as DataGrid).Tag;
                LoadOperation<Proj_ReportInfo> lo = this._pdc.Load(this._pdc.GetProj_ReportInfoByProjectIDQuery(projectid));
                lo.Completed += (s, ev) =>
                {
                    IEnumerator<Proj_ReportInfo> ie = lo.Entities.GetEnumerator();
                    ObservableCollection<Proj_ReportInfo> reportInfoList = new ObservableCollection<Proj_ReportInfo>();
                    reportInfoList.Clear();
                    while (ie.MoveNext())
                    {
                        reportInfoList.Add(ie.Current);
                    }
                    (sender as DataGrid).ItemsSource = reportInfoList;
                };
            }
        }

        #endregion
        #endregion

        #region 页面处理方法
        /// <summary>
        /// 对客户信息进行处理
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Query_Completed(object sender, EventArgs e)
        {
            try
            {
                myBusyIndicator.IsBusy = false;
                LoadOperation<Cust_Organization> result = (LoadOperation<Cust_Organization>)sender;
                if (result.IsComplete)
                {
                    if (result.TotalEntityCount >= 1)
                    {
                        List<Cust_Organization> tempsu;
                        tempsu = result.Entities.ToList<Cust_Organization>();
                        CustDataForm.CurrentItem = tempsu[0];
                        this.Title = tempsu[0].Name;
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
        /// 对联系人处理
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void CPQuery_Completed(object sender, EventArgs e)
        {
            try
            {
                InvokeOperation<List<Cust_ConnectionPerson>> result = (InvokeOperation<List<Cust_ConnectionPerson>>)sender;
                if (result.HasError)
                {
                    ErrorWindow.CreateNew(result.Error);
                }
                else if (result.IsComplete)
                {
                    ObservableCollection<Cust_ConnectionPerson> tempppcs = new ObservableCollection<Cust_ConnectionPerson>();
                    if (result.Value.Count >= 1)
                    {
                        foreach (Cust_ConnectionPerson tempppc in result.Value.ToList())
                        {
                            tempppcs.Add(tempppc);
                        }
                    }
                    CPGrid.ItemsSource = tempppcs;
                    CPGrid.UpdateLayout();
                    //如果用户之前点击联系人进入页面则直接到联系人TAB
                    if (_CPID != -2)
                    {
                        CPTabItem.IsSelected = true;

                        int i = 0;
                        foreach (Cust_ConnectionPerson temp in tempppcs)
                        {
                            if (_CPID.Equals(temp.ID))
                            {
                                CPGrid.SelectedIndex = i;
                                break;
                            }
                            i++;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.InnerException);
            }
        }

        private void ContractListQuery_Completed(object sender, EventArgs e)
        {
            try
            {
                InvokeOperation<List<spGetContract_BaseInfoByCondition_Result>> result = (InvokeOperation<List<spGetContract_BaseInfoByCondition_Result>>)sender;
                if (result.Value.Count >= 1)
                {
                    List<spGetContract_BaseInfoByCondition_Result> tempcos = result.Value;
                    ListInfoView.Clear();
                    foreach (spGetContract_BaseInfoByCondition_Result tempco in tempcos)
                    {
                        Cust_ContractBaseInfoWithOther tempcowcp = new Cust_ContractBaseInfoWithOther();
                        tempcowcp.CustContractBaseInfo = tempco;
                        ListInfoView.Add(tempcowcp);
                    }
                    ContractGrid.ItemsSource = ListInfoView;
                }
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.Message);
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
                    myFileBox.Directory = Path.Combine(this._modulePath, _CustID.ToString() + "\\CustInfFile");
                    break;
                case "CPTabItem":
                    SetFileBox(_moduleID + "002");
                    myFileBox.Directory = Path.Combine(this._modulePath, _CustID.ToString() + "\\CPFile\\" + pathID.ToString());
                    break;
                case "ContractTabItem":
                    SetFileBox(_moduleID);
                    myFileBox.Directory = Path.Combine(this._modulePath, _CustID.ToString() + "\\ProjectFile\\" + pathID.ToString());
                    break;
            }

        }

        #region 操作联系人方法
        /// <summary>
        /// 提交返回操作
        /// </summary>
        /// <param name="submitOperation"></param>
        private void CPSubmitCallback(SubmitOperation submitOperation)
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
                        MessageBox.Show(PageStrings.CustomerPage_SaveCPCompleted, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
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
        private void CPDeleteCallback(SubmitOperation submitOperation)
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
                        MessageBox.Show(PageStrings.CustomerPage_DeleteCPSuccess, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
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
        /// 保存联系人信息
        /// </summary>
        /// <param name="currentPPC"></param>
        private void CPSaveData(Cust_ConnectionPerson currentPPC)
        {
            try
            {
                this.CPDataForm.CommitEdit();
                if (currentPPC.ID == -1)
                {
                    currentPPC.CreateTime = DateTime.Now;

                    this._cdc.Cust_ConnectionPersons.Add(currentPPC);
                    this._cdc.SubmitChanges(CPSubmitCallback, null);
                }
                else
                {
                    //修改联系人信息
                    this._cdc.SubmitChanges(CPSubmitCallback, null);
                }
            }
            catch (Exception ex)
            {
                this.CPDataForm.CancelEdit();
                ErrorWindow.CreateNew(ex.InnerException.ToString());
            }
        }
        #endregion   

        #region 操作客户信息方法
        /// <summary>
        /// 提交返回操作
        /// </summary>
        /// <param name="submitOperation"></param>
        private void CustSubmitCallback(SubmitOperation submitOperation)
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
                        MessageBox.Show(PageStrings.CustomerPage_SaveCompleted, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                        _CustID = ((Cust_Organization)CustDataForm.CurrentItem).CustID;
                        this.IsEditor = true;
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
        /// 保存客户信息
        /// </summary>
        /// <param name="currentUM"></param>
        private void CustSaveData(Cust_Organization currentUM)
        {
            try
            {
                this.CustDataForm.CommitEdit();
                if (currentUM.CustID == -1)
                {
                    //生成客户代码
                    //_CustID = -1;
                    currentUM.CreateTime = DateTime.Now;

                    this._cdc.Cust_Organizations.Add(currentUM);
                    this._cdc.SubmitChanges(CustSubmitCallback, null);
                }
                else
                {
                    //修改客户信息
                    this._cdc.SubmitChanges(CustSubmitCallback, null);
                }
            }
            catch (Exception ex)
            {
                this.CustDataForm.CancelEdit();
                ErrorWindow.CreateNew(ex.InnerException.ToString());
            }            
        }
        #endregion      

        #endregion

        #region 菜单设置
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
                MenuSettings.AddItemToMenus(popupMenu, 2, "RemoveItemMenu", "删    除", false, Menu_RemoveItem, "/Assets/Resources/Icons/ActionIcon/delete.png");
                if (popupMenu.Items.Count > 0)
                {
                    popupMenu.TriggerLeftClick(sender, sender, e);
                }
            }
            else
            {
                Cust_ContractBaseInfoWithOther selectItem = ContractGrid.SelectedItem as Cust_ContractBaseInfoWithOther;
                if (selectItem != null && selectItem.CustContractBaseInfo != null)
                {
                    if (selectItem.CustContractBaseInfo.IsEditor == 1)
                    {
                        MenuSettings.AddItemToMenus(popupMenu, 0, "ShareItemMenu", "共享设置", false, ImgShare_MouseLeftButtonUp, "/Assets/Resources/Icons/MenuIcon/Increase.png");
                        MenuSettings.AddItemToMenus(popupMenu, 1, "ModifyItemMenu", "修    改", false, Menu_ModifyItem, "/Assets/Resources/Icons/ActionIcon/edit.png");
                        MenuSettings.AddItemToMenus(popupMenu, 2, "RemoveItemMenu", "删    除", false, Menu_RemoveItem, "/Assets/Resources/Icons/ActionIcon/delete.png");
                        if (popupMenu.Items.Count > 0)
                        {
                            popupMenu.TriggerLeftClick(sender, sender, e);
                        }
                    }
                }
            }
        }
        private void ModifyContractBaseInfoData()
        {
            Cust_ContractBaseInfoWithOther selectItem = ContractGrid.SelectedItem as Cust_ContractBaseInfoWithOther;
            if (selectItem != null)
            {
                Cust_Organization cust = CustDataForm.CurrentItem as Cust_Organization;
                if (cust != null)
                {
                    ContractWindow contWin = new ContractWindow(DataConfigModel.Instance.ModuleIDByPage["ContractPage"], selectItem.CustContractBaseInfo.NameWithNumber, "/Customer/Contract", true, selectItem.CustContractBaseInfo.ContractID, cust.CustID, cust.Channel ?? 0, cust.Sales);
                    contWin.IsEditor = selectItem.CustContractBaseInfo.IsEditor == 1 ? true : false;
                    contWin.Show();
                }
            }
        }
        /// <summary>
        /// 删除合同信息
        /// </summary>
        /// <param name="currentFB"></param>
        private void DeleteContractBaseInfoData()
        {
            MessageBoxResult result = MessageBox.Show(string.Format(PageStrings.ContractPage_DeleteingItem, (ContractGrid.SelectedItem as Cust_ContractBaseInfoWithOther).CustContractBaseInfo.Name), OtherStrings.MessageBox_Title, MessageBoxButton.OKCancel);
            if (result == MessageBoxResult.OK)
            {
                spGetContract_BaseInfoByCondition_Result cc = (ContractGrid.SelectedItem as Cust_ContractBaseInfoWithOther).CustContractBaseInfo;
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
                            MessageBox.Show(PageStrings.ContractListPage_Reduplicate, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                        }
                        else
                        {
                            if (cc != null)
                            {
                                _proceduredc.DeleteProcedure("Contract_BaseInfo", cc.ContractID, " and ContractID=" + cc.ContractID, lo =>
                                {
                                    if (lo.IsComplete)
                                    {
                                        if (lo.Value)
                                        {
                                            myBusyIndicator.IsBusy = false;
                                            MessageBox.Show(string.Format(PageStrings.ContractPage_DeleteSuccess, cc.Name));
                                            ListInfoView.Remove(ContractGrid.SelectedItem as Cust_ContractBaseInfoWithOther);
                                        }
                                        else
                                        {
                                            MessageBox.Show(PageStrings.ContractListPage_Reduplicate);
                                        }
                                    }
                                }, null);
                            }
                        }
                    }, null);

                }
            }
        }
        void ImgShare_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            Cust_ContractBaseInfoWithOther selectItem = ContractGrid.SelectedItem as Cust_ContractBaseInfoWithOther;
            if (selectItem != null)
            {
                Windows.ShareWindow window = new Windows.ShareWindow(selectItem.CustContractBaseInfo.ContractID, Windows.ShareTable.Contract_BaseInfo);
                window.Show();
            }
        }
        void Menu_RemoveItem(object sender, MouseButtonEventArgs e)
        {
            if (ContractGrid.SelectedItem != null)
            {
                DeleteContractBaseInfoData();
            }
        }
        void Menu_ModifyItem(object sender, MouseButtonEventArgs e)
        {
            ModifyContractBaseInfoData();
        }
        #endregion

        private void ContractGrid_LoadingRow(object sender, DataGridRowEventArgs e)
        {
            HyperlinkButton ContractHyperLink = ContractGrid.Columns[1].GetCellContent(e.Row).FindName("ContractHyperLink") as HyperlinkButton;
            Cust_ContractBaseInfoWithOther rowItem = e.Row.DataContext as Cust_ContractBaseInfoWithOther;
            if (rowItem != null && rowItem.CustContractBaseInfo!=null)
            {
                if (rowItem.CustContractBaseInfo.IsEditor == 1)
                {
                    ContractGrid.Columns[0].Visibility = System.Windows.Visibility.Visible;
                    //ContractHyperLink.Click += ContractHyperLink_Click;
                }
                else
                {
                    ContractGrid.Columns[0].Visibility = System.Windows.Visibility.Collapsed;
                    //ContractHyperLink.Click -= ContractHyperLink_Click;
                }
            }
        }

    }
}
