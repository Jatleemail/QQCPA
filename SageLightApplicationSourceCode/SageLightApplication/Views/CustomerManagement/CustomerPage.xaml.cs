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
    public partial class CustomerPage : Page
    {
        private string _moduleID = string.Empty;
        private string _modulePath = string.Empty;
        private bool _allowOpen = false;
        private CustomerDomainContext _cdc = new CustomerDomainContext();
        private ProjectDomainContext _pdc = new ProjectDomainContext();
        private int _CustID;
        private int _CPID;
        //记录是否初始化完成
        private bool _initialized = false;
        //记录tab在哪个页面
        private string _NowTab = "BaseInfoTabItem";

        #region 初始化页面
        public CustomerPage()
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

                if (this.NavigationContext.QueryString.ContainsKey("CustID"))
                {
                    int.TryParse(this.NavigationContext.QueryString["CustID"], out _CustID);
                }

                if (this.NavigationContext.QueryString.ContainsKey("CPID"))
                {
                    int.TryParse(this.NavigationContext.QueryString["CPID"], out _CPID);
                }
            }
        }

        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            SetToobar();
            SetFileBox();
            SetPageData();

            if (_CustID == -1)
            {
                myToolbar_ToolbarAction(myToolbar, new ToolbarEventArgs(Constants.ToolbarAction.Create, string.Empty));
            }
            this.myToolbar.BBSButton.Visibility = Visibility.Collapsed;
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
                case "ProjectTabItem":
                    SetToobarInProject();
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
                case "ProjectTabItem":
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
        private void SetButtonStatusInCustInf()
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

        #region 当TAB在联系人时
        private void SetToobarInCP()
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
        private void SetToobarInProject()
        {
            myToolbar.CreateButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.ModifyButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.DeleteButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.SaveButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.CancelButton.Visibility = System.Windows.Visibility.Visible;
            bool[] _userPermissions = GetUserPermission.GetModulePermission(_moduleID);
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
            //else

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
        private void SetButtonStatusInProject()
        {
            myToolbar.CreateButton.IsEnabled = false;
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

                var query1 = _cdc.GetConnectionPersonByCustID(custIDs);
                query1.Completed += new EventHandler(CPQuery_Completed);

                var query2 = this._pdc.Load(_pdc.GetProjectInfoByCustIDQuery(_CustID));
                query2.Completed += new EventHandler(ProListQuery_Completed);

                myBusyIndicator.IsBusy = true;
            }

        }

        /// <summary>
        /// 设置数据
        /// </summary>
        private void SetCustDataFieldData()
        {
            //设置文件控件初始路径
            SetFileBoxPath();
            Binding tempBinding;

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

            //渠道
            ComboBox channelComboBox = (ComboBox)CustDataForm.FindNameInContent("ChannelComboBox");
            channelComboBox.ItemsSource = CommonDataModel.Instance.Channel;
            tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("Channel");
            tempBinding.Mode = BindingMode.TwoWay;
            channelComboBox.SetBinding(ComboBox.SelectedValueProperty, tempBinding);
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
                        ProjectGrid.SelectedIndex = -1;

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
        /// 选择了相关项目的一项
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void ProjectGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {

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
                case "ProjectTabItem":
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

                    CustSaveData(co);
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
            MultiSelectWindow userMSW;
            Cust_Organization tempSU = CustDataForm.CurrentItem as Cust_Organization;
            if (!string.IsNullOrEmpty(tempSU.Sales))
            {
                string[] ids = tempSU.Sales.Split(',');
                object[] idsint = StringArrayToIntArray(ids);
                userMSW = new MultiSelectWindow(idsint, Constants.MultiSelectItemType.SalesUser);
            }
            else
            {
                userMSW = new MultiSelectWindow(Constants.MultiSelectItemType.SalesUser, false);
            }

            userMSW.Unloaded += (s, te) =>
            {
                MultiSelectWindow tempmsw = s as MultiSelectWindow;
                if (tempmsw.DialogResult == true)
                {
                    tempSU.Sales = tempmsw.ItemsToString(tempmsw.ItemStatusList);
                }
            };
            userMSW.Show();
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
                        _cdc.Cust_ConnectionPersons.Remove(cp);
                        this._cdc.SubmitChanges(CPDeleteCallback, null);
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
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Back)
            {
                if (this.NavigationService.CanGoBack)
                {
                    this.NavigationService.GoBack();
                }
            }
        }
        #endregion

        #region 当TAB在相关项目时
        private void ToolBarInProject(object sender, ToolbarEventArgs e)
        {
            if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Create)
            {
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
                myToolbar_ToolbarAction(sender, new ToolbarEventArgs(Constants.ToolbarAction.Cancel, string.Empty));
                _CPID = -2;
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

        //显示指定项目的详细信息
        private void ProjectHyperLink_Click(object sender, RoutedEventArgs e)
        {
            string pmid = DataConfigModel.Instance.ModuleIDByPage["ProjectInfoPage"];
            if (SystemMenu.AllSystemModule.Any(c => c.ModuleID.Equals(pmid)))
            {
                Sys_Module tempsm = SystemMenu.AllSystemModule.First(c => c.ModuleID.Equals(pmid));
                string strUri = string.Format("/Views/ProjectManagement/ProjectInfoPage.xaml" + "?ID={0}&Name={1}&Path={2}&Open={3}&ProjectID={4}", tempsm.ModuleID, tempsm.ModuleName, tempsm.FilePath, tempsm.isRemoteOpen, (sender as HyperlinkButton).Tag.ToString());
                this.NavigationService.Navigate(new Uri((strUri), UriKind.Relative));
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

        private void ProListQuery_Completed(object sender, EventArgs e)
        {
            try
            {
                LoadOperation<spGetProjectListByCondition_Result> result = (LoadOperation<spGetProjectListByCondition_Result>)sender;
                ObservableCollection<spGetProjectListByCondition_Result> projectCollection;
                projectCollection = new ObservableCollection<spGetProjectListByCondition_Result>();
                if (result.TotalEntityCount >= 1)
                {
                    IEnumerator<spGetProjectListByCondition_Result> ie = result.Entities.GetEnumerator();
                    while (ie.MoveNext())
                    {
                        projectCollection.Add(ie.Current);
                    }
                }
                ProjectGrid.ItemsSource = projectCollection;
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
                case "ProjectTabItem":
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
    }
}
