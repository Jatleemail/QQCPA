using System;
using System.Linq;
using System.Collections.Generic;
using System.ServiceModel.DomainServices.Client;
using System.Windows;
using System.Windows.Controls;
using SageLightApplication.Helpers;
using SageLightApplication.Controls;
using SageLightApplication.Models;
using SageLightApplication.Web.Models;
using SageLightApplication.Web.Services;
using SageLightApplication.Assets.Resources;
using System.Windows.Data;
using System.IO;
using SageLightApplication.Windows;
using System.Collections.ObjectModel;
using SageLightApplication.Lib.Definitions;
using SageLightApplication.Views.CustomerManagement;
using SageLightApplication.Lib.Helper;

namespace SageLightApplication.Views.ProjectManagement
{
    public partial class BasicInfoControl : UserControl, IProjectControl
    {
        #region 属性设置
        private ProjectDomainContext _projectContext = new ProjectDomainContext();
        private FlowDomainContext _flowContext = new FlowDomainContext();

        public FlowDomainContext FlowContext
        {
            get { return _flowContext; }
            set { _flowContext = value; }
        }
        public ProjectInfoWindow ParentPage { get; set; }
        private string _moduleName;
        private string _modulePath;
        private bool _allowOpen;
        private FlowWindow _flowWindow;
        private bool _isNewProject = false;
        //是否需要清除服务对象和客户内容
        private bool _isClearList = false;
        private CustomerDomainContext _cdc = new CustomerDomainContext();

        private int _contractID;
        /// <summary>
        /// 从合同建立项目时，携带的合同ID
        /// </summary>
        public int ContractID
        {
            get { return _contractID; }
            set { _contractID = value; }
        }
        private int _channelID;
        /// <summary>
        /// 从合同建立项目时，携带的渠道ID
        /// </summary>
        public int ChannelID
        {
            get { return _channelID; }
            set { _channelID = value; }
        }
        private int _salesUserID;
        /// <summary>
        /// 从合同建立项目时，携带的业务人员ID
        /// </summary>
        public int SalesUserID
        {
            get { return _salesUserID; }
            set { _salesUserID = value; }
        }

        private double _totalRevieveAmount;

        public double TotalRevieveAmount
        {
            get { return _totalRevieveAmount; }
            set { _totalRevieveAmount = value; }
        }
        private Dictionary<int, List<Sys_FileDictionary>> FileDictionry = new Dictionary<int, List<Sys_FileDictionary>>();
        #endregion

        #region 控件初始化
        public BasicInfoControl()
        {
            InitializeComponent();
            this.DataContext = this;
        }

        private void UserControl_Loaded(object sender, RoutedEventArgs e)
        {
            if (_projectID == 0)
            {
                //显示创建项目
                CreateData();
            }
            else
            {
                RefreshData();
                BaseInfoDataForm.CancelEdit();
            }
            ParentPage.ProjectToolbar.CancelButton.IsEnabled = false;
            //创建服务类型临时字典
            List<Sys_FileDictionary> LIST38 = new List<Sys_FileDictionary>();
            List<Sys_FileDictionary> LIST57 = new List<Sys_FileDictionary>();
            List<Sys_FileDictionary> LISTD = new List<Sys_FileDictionary>();
            foreach(Sys_FileDictionary sf in DictionaryModel.Instance.ServiceSystemLevel2)
            {
                switch (sf.FileDictionaryID)
                {
                    case 38:
                        LIST38.Add(sf);
                        if (!FileDictionry.ContainsKey(2))
                            FileDictionry.Add(2, LIST38);
                        break;
                    case 57:
                        LIST57.Add(sf);
                        if (!FileDictionry.ContainsKey(3))
                            FileDictionry.Add(3, LIST57);
                        break;
                    default:
                        LISTD.Add(sf);
                        break;
                }
            }
            if (!FileDictionry.ContainsKey(1))
                FileDictionry.Add(1, LISTD);
        }

        private void BaseInfoDataForm_ContentLoaded(object sender, DataFormContentLoadEventArgs e)
        {
            //当从合同建立项目时，加载合同携带的信息
            Proj_BaseInfo pro = BaseInfoDataForm.CurrentItem as Proj_BaseInfo;
            if (this.ContractID != 0)
            {
                TextBox text = (TextBox)BaseInfoDataForm.FindNameInContent("ContractTextBox");
                text.Tag = this.ContractID;
                text.IsEnabled = false;
                pro.ContractID = this.ContractID;
            }
            if (this.ChannelID != 0)
            {
                TextBox channelText = (TextBox)this.BaseInfoDataForm.FindNameInContent("ChannelTextBox");
                channelText.Tag = this.ChannelID;
                channelText.IsEnabled = false;
                pro.ChannelID = this.ChannelID;
            }
            if (this.SalesUserID != 0)
            {
                TextBox saleUserText = (TextBox)this.BaseInfoDataForm.FindNameInContent("SalesTextBox");
                saleUserText.Tag = this.SalesUserID;
                saleUserText.IsEnabled = false;
                pro.SalesUserID = this.SalesUserID;
            }
            SetListBoxData();
            SetFileBoxData();
            SetViewButton();
        }

        private void SetViewButton()
        {
            if (BaseInfoDataForm.Mode == DataFormMode.ReadOnly)
            {
                Button btn = (Button)BaseInfoDataForm.FindNameInContent("ViewContractButton");
                btn.IsEnabled = true;
                ListBox ServiceTargetListBox = (ListBox)BaseInfoDataForm.FindNameInContent("ServiceTargetListBox");
                ServiceTargetListBox.IsEnabled = true;
                ListBox CustomerListBox = (ListBox)BaseInfoDataForm.FindNameInContent("CustomerListBox");
                CustomerListBox.IsEnabled = true;
            }
        }

        private void SetToolbarStatus(Int16 projectStatus)
        {
            //项目状态为“完成”“结束”“终止”则不能修改基本信息
            //文件管理器不能删除文件和删除文件
            if (DataConfigModel.Instance.ProjectStatus["Complete"].DatabaseValue == projectStatus ||
                DataConfigModel.Instance.ProjectStatus["Finish"].DatabaseValue == projectStatus ||
                DataConfigModel.Instance.ProjectStatus["Abort"].DatabaseValue == projectStatus ||
                (!WebContext.Current.User.isProjectChangeUser
                && DataConfigModel.Instance.ProjectStatus["NotStart"].DatabaseValue != projectStatus)
                )
            {
                ParentPage.ProjectToolbar.ModifyButton.IsEnabled = false;
                ParentPage.ProjectToolbar.DeleteButton.IsEnabled = false;
                ParentPage.ProjectToolbar.SaveButton.IsEnabled = false;
                //myFileBox.DeleteFileButton.IsEnabled = false;
            }
            if (DataConfigModel.Instance.ProjectStatus["NotStart"].DatabaseValue == projectStatus)
            {
                ParentPage.ProjectToolbar.DeleteButton.IsEnabled = true;
            }
            if (DataConfigModel.Instance.ProjectStatus["Process"].DatabaseValue == projectStatus)
            {
                ParentPage.ProjectToolbar.DeleteButton.IsEnabled = false;
            }
            ParentPage.ProjectToolbar.SaveButton.IsEnabled = true;
        }
        #endregion

        #region 设置控件内容
        private void SetListBoxData()
        {
            TextBox contractText = (TextBox)this.BaseInfoDataForm.FindNameInContent("ContractTextBox");
            if (contractText != null && contractText.Tag != null && int.Parse(contractText.Tag.ToString()) != 0)
            {
                _cdc.GetSplitIDToName("Contract_BaseInfo", contractText.Tag.ToString(), lo =>
                {
                    if (lo.IsComplete)
                    {
                        if (lo.Value != null)
                        {
                            contractText.Text = lo.Value;
                        }
                    }
                }, null);
                //设置客户和服务对象
                List<string> filters = new List<string>();
                string filter = "ContractID:" + contractText.Tag;
                filters.Add(filter);
                _cdc.MainGetContractByUserID(0, true, 0, 0, false, filters, lo =>
                {
                    if (lo.IsComplete && lo.Value != null)
                    {
                        spGetContract_BaseInfoByCondition_Result item = lo.Value.SingleOrDefault();
                        if (item != null)
                        {
                            GetCurrentCustomer(item.Customers, true);
                            GetCurrentCustomer(item.ServiceOrganization, false);
                        }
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
            //项目状态列表            
            ComboBox statusComboBox = (ComboBox)BaseInfoDataForm.FindNameInContent("StatusComboBox");
            statusComboBox.ItemsSource = DictionaryModel.Instance.ProjectStatus;

            //地域列表            
            ComboBox regionComboBox = (ComboBox)BaseInfoDataForm.FindNameInContent("RegionComboBox");
            regionComboBox.ItemsSource = CommonDataModel.Instance.Region;
            //机构列表            
            ComboBox institutionComboBox = (ComboBox)BaseInfoDataForm.FindNameInContent("InstitutionComboBox");
            institutionComboBox.ItemsSource = CommonDataModel.Instance.Institution;
            institutionComboBox.SelectionChanged += institutionComboBox_SelectionChanged;
            //年度列表
            ComboBox annualComboBox = (ComboBox)BaseInfoDataForm.FindNameInContent("AnnualComboBox");
            annualComboBox.ItemsSource = CommonDataModel.Instance.Annual;
            //服务类型列表
            ComboBox serviceTypeComboBox = (ComboBox)BaseInfoDataForm.FindNameInContent("ServiceTypeComboBox");
            serviceTypeComboBox.ItemsSource = DictionaryModel.Instance.ServiceSystemLevel2;
            ////业务人员列表            
            //ComboBox salesComboBox = (ComboBox)BaseInfoDataForm.FindNameInContent("SalesComboBox");
            //salesComboBox.ItemsSource = CommonDataModel.Instance.SalesUser;
            //部门列表
            ComboBoxTree organizationComboBox = (ComboBoxTree)BaseInfoDataForm.FindNameInContent("OrganizationComboBox");
            organizationComboBox.ItemsSource = CommonDataModel.Instance.Organization;
            Binding binding = new Binding();
            binding.Mode = BindingMode.TwoWay;
            binding.Path = new PropertyPath("OrganizationID");
            organizationComboBox.SetBinding(ComboBoxTree.SelectedValueProperty, binding);

            //项目经理列表            
            ComboBox pmComboBox = (ComboBox)BaseInfoDataForm.FindNameInContent("PMComboBox");
            pmComboBox.ItemsSource = CommonDataModel.Instance.PmUser;

            //工作方式列表            
            ComboBox workingModeComboBox = (ComboBox)BaseInfoDataForm.FindNameInContent("WorkingModeComboBox");
            workingModeComboBox.ItemsSource = DictionaryModel.Instance.WorkingMode;

            if (_isClearList)
            {
                //根据合同选取客户列表
                ListBox customerListBox = (ListBox)BaseInfoDataForm.FindNameInContent("CustomerListBox");
                customerListBox.ItemsSource = null;

                //根据合同选取服务对象列表
                ListBox serviceTargetListBox = (ListBox)BaseInfoDataForm.FindNameInContent("ServiceTargetListBox");
                serviceTargetListBox.ItemsSource = null;
                _isClearList = false;
            }
        }

        void institutionComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            ComboBox cb = sender as ComboBox;
            if (cb != null)
            {
                if (cb.SelectedValue != null && cb.SelectedValue.ToString() != "0")
                {
                    ComboBox serviceTypeComboBox = (ComboBox)BaseInfoDataForm.FindNameInContent("ServiceTypeComboBox");
                    KeyValuePair<int,List<Sys_FileDictionary>> sfs = FileDictionry.FirstOrDefault(it => it.Key == int.Parse(cb.SelectedValue.ToString()));
                    serviceTypeComboBox.ItemsSource = sfs.Value;
                }
            }
        }
       
        /// <summary>
        /// 设置文件管理控件
        /// </summary>
        private void SetFileBoxData()
        {
            if (ParentPage != null)
            {
                Sys_Module sm = GetSystemModule.GetModuleByModuleID(this.ParentPage.ModuleID + this._moduleSubID);
                if (sm != null)
                {
                    this._moduleName = sm.ModuleName;
                    this._modulePath = sm.FilePath;
                    this._allowOpen = (bool)sm.isRemoteOpen;
                    myFileBox.SetPermissionAndButton(this.ParentPage.ModuleID + this._moduleSubID);
                    if ((BaseInfoDataForm.CurrentItem as Proj_BaseInfo).ProjectID != 0)
                        myFileBox.Directory = Path.Combine(this._modulePath, (BaseInfoDataForm.CurrentItem as Proj_BaseInfo).ProjectID.ToString());
                }
            }
        }

        /// <summary>
        /// 根据合同ID获得客户信息,或者服务对象
        /// </summary>
        /// <param name="Customers">合同编号</param>
        /// <param name="isCustomer">是否为客户</param>
        /// <returns></returns>
        private void GetCurrentCustomer(string Customers,bool isCustomer)
        {
            List<string> filters = new List<string>();
            string filter  = "CustID:"+Customers;
            filters.Add(filter);
            _cdc.spGetCust_OrganizationByCondition(0, true, 0, 0, false, filters, lo =>
            {
                if (lo.IsComplete)
                {
                    if (isCustomer)
                    {
                        ListBox customerListBox = (ListBox)BaseInfoDataForm.FindNameInContent("CustomerListBox");
                        customerListBox.ItemsSource = lo.Value;
                    }
                    else
                    {
                        ListBox serviceTargetListBox = (ListBox)BaseInfoDataForm.FindNameInContent("ServiceTargetListBox");
                        serviceTargetListBox.ItemsSource = lo.Value;
                    }
                }
            }, null);
        }
        
        /// <summary>
        /// 生成项目名称
        /// </summary>
        /// <param name="info"></param>
        /// <returns></returns>
        private string SetProjectName(int custid, Proj_BaseInfo info, string custName)
        {
            string projectName = string.Empty;
            projectName = custName;
            projectName = projectName + CommonDataModel.Instance.Annual.Where(c => c == info.Annual).SingleOrDefault();
            projectName = projectName + DictionaryModel.Instance.ServiceSystemLevel2.Where(c => c.FileDictionaryID == info.ServiceTypeID).SingleOrDefault().Name;
            return projectName;
        }
        //设置当前流程控制
        private void SetCurrentFlowControl()
        {
            _flowContext.GetDealFlowByTransationGUID((BaseInfoDataForm.CurrentItem as Proj_BaseInfo).TransationGUID,
                 c =>
                 {
                     string currentUser = WebContext.Current.User.UserID + ",";
                     string dealUser = string.Empty;
                     if (c.Value != null)
                     {
                         dealUser = c.Value.ToDoUser + ",";
                     }
                     if (dealUser.Contains(currentUser) || dealUser == ",") 
                     {
                         ParentPage.ProjectToolbar.GotoButton.Visibility = Visibility.Visible;
                     }
                 }, null);
        }
        #endregion

        #region 实现IProjectControl接口
        private string _moduleSubID = "001";
        public string ModuleSubID
        {
            get { return _moduleSubID; }
        }

        int _projectID;
        public int ProjectID
        {
            get { return _projectID; }
            set { _projectID = value; }
        }

       
        public void CreateData()
        {
            //如果当前是空数据则直接创建新数据项
            if (BaseInfoDataForm.CurrentItem != null)
            {
                //如果项目还在创建中则不需要再新创建对象
                if ((BaseInfoDataForm.CurrentItem as Proj_BaseInfo).ProjectID != 0)
                {
                    BaseInfoDataForm.CurrentItem = new Proj_BaseInfo();
                }
            }
            else
            {
                BaseInfoDataForm.CurrentItem = new Proj_BaseInfo();
            }
            _isNewProject = true;
            //新建清除服务对象和客户残留数据
            _isClearList = true;
            ParentPage.ProjectName = string.Empty;
            ParentPage.ProjectNumber = string.Empty;
            ParentPage.ProjectToolbar.StartButton.IsEnabled = false;
            ParentPage.ProjectToolbar.SaveButton.IsEnabled = true;
            ParentPage.ProjectToolbar.BBSButton.IsEnabled = false;
            ParentPage.ProjectToolbar.CancelButton.IsEnabled = true;
            myFileBox.IsEnabled = false;
            ParentPage.ProjectToolbar.DeleteButton.IsEnabled = false;
            ParentPage.ProjectToolbar.CancelButton.IsEnabled = true;
            ParentPage.ProjectToolbar.RefreshButton.IsEnabled = false;
            ParentPage.ProjectToolbar.CreateButton.IsEnabled = false;
            BaseInfoDataForm.BeginEdit();
            ParentPage.DiableTabItem();
            //新创建项目时，流程控件、BBS、打印、导出不可见
            ParentPage.ProjectFlowControl.Visibility = Visibility.Collapsed;
            ParentPage.ProjectToolbar.BBSButton.Visibility = Visibility.Collapsed;
            ParentPage.ProjectToolbar.PrintButton.Visibility = Visibility.Collapsed;
            ParentPage.ProjectToolbar.ExportButton.Visibility = Visibility.Collapsed;
            //新创建项目时，创建、修改、保存、刷新、取消可见
            ParentPage.ProjectToolbar.CreateButton.Visibility = Visibility.Visible;
            ParentPage.ProjectToolbar.ModifyButton.Visibility = Visibility.Visible;
            ParentPage.ProjectToolbar.SaveButton.Visibility = Visibility.Visible;
            ParentPage.ProjectToolbar.RefreshButton.Visibility = Visibility.Visible;
            ParentPage.ProjectToolbar.CancelButton.Visibility = Visibility.Visible;
        }

        public void ModifyData()
        {
            if (BaseInfoDataForm.CurrentItem != null)
            {
                BaseInfoDataForm.BeginEdit();
                short status = (BaseInfoDataForm.CurrentItem as Proj_BaseInfo).Status;
                if (DataConfigModel.Instance.ProjectStatus["NotStart"].DatabaseValue != status
                    && !WebContext.Current.User.isProjectChangeUser)
                {
                    IList<DataField> ilist = BaseInfoDataForm.ChildrenOfType<DataField>();
                    foreach (DataField df in ilist)
                    {
                        switch (df.Name)
                        {
                            case "ContractField":
                                df.IsEnabled = false;
                                break;
                            case "RefField":
                                df.IsEnabled = false;
                                break;
                            case "InstField":
                                df.IsEnabled = false;
                                break;
                            case "ServiceField":
                                df.IsEnabled = false;
                                break;
                            case "AnnualField":
                                df.IsEnabled = false;
                                break;
                            case "DepartField":
                                df.IsEnabled = false;
                                break;
                            case "PMField":
                                df.IsEnabled = false;
                                break;
                            case "AsField":
                                df.IsEnabled = false;
                                break;
                            case "WorkTypeField":
                                df.IsEnabled = false;
                                break;
                            case "OutBeginDateField":
                                df.IsEnabled = false;
                                break;
                            case "OutEndDateField":
                                df.IsEnabled = false;
                                break;
                            case "WorkEndDateField":
                                df.IsEnabled = false;
                                break;
                        }
                    }

                }
                ParentPage.ProjectToolbar.CancelButton.IsEnabled = true;
            }
        }

        public void SaveData()
        {
            ParentPage.ProjectBusyIndicator.IsBusy = true;
            if ((BaseInfoDataForm.CurrentItem as Proj_BaseInfo).ProjectID == 0)
            {
                //新增基本信息
                if ((BaseInfoDataForm.CurrentItem as Proj_BaseInfo).Name == null)
                {
                    ListBox customerListBox = (ListBox)BaseInfoDataForm.FindNameInContent("CustomerListBox");
                    if (customerListBox.Items.Count != 0)
                    {
                        (BaseInfoDataForm.CurrentItem as Proj_BaseInfo).Name =
                            SetProjectName((customerListBox.Items[0] as spGetCust_OrganizationByCondition_Result).CustID, (BaseInfoDataForm.CurrentItem as Proj_BaseInfo), (customerListBox.Items[0] as spGetCust_OrganizationByCondition_Result).Name);
                        ParentPage.ProjectName = (BaseInfoDataForm.CurrentItem as Proj_BaseInfo).Name;
                    }
                    (BaseInfoDataForm.CurrentItem as Proj_BaseInfo).TransationGUID = Guid.NewGuid().ToString().ToUpper();
                    (BaseInfoDataForm.CurrentItem as Proj_BaseInfo).Status = (Int16)DataConfigModel.Instance.ProjectStatus["NotStart"].DatabaseValue;
                    (BaseInfoDataForm.CurrentItem as Proj_BaseInfo).CreateUserID = WebContext.Current.User.UserID;
                    //(BaseInfoDataForm.CurrentItem as Proj_BaseInfo).isDelete = false;
                }
                if ((BaseInfoDataForm.CurrentItem as Proj_BaseInfo).CreateTime == null)
                {
                    (BaseInfoDataForm.CurrentItem as Proj_BaseInfo).CreateTime = DateTime.Now;
                    (BaseInfoDataForm.CurrentItem as Proj_BaseInfo).BeginTime = DateTime.Now;
                }

                if (BaseInfoDataForm.ValidateItem())
                {
                    this._projectContext.Proj_BaseInfos.Add(BaseInfoDataForm.CurrentItem as Proj_BaseInfo);
                }
                else
                {
                    ParentPage.ProjectBusyIndicator.IsBusy = false;
                }
            }
            if (BaseInfoDataForm.ValidateItem())
            {
                this.BaseInfoDataForm.CommitEdit();
                this._projectContext.SubmitChanges(c =>
                    {
                        if (c.IsComplete)
                        {
                            ParentPage.ProjectBusyIndicator.IsBusy = false;
                            MessageBox.Show(PageStrings.ProjectPage_SaveBasicInfoSuccess, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                            //存储完成后显示启动按钮
                            if (_isNewProject)
                            {                            
                                ParentPage.ProjectToolbar.StartButton.Visibility = System.Windows.Visibility.Visible;
                                ParentPage.ProjectToolbar.StartButton.IsEnabled = true;
                                myFileBox.IsEnabled = true;
                            }
                            ParentPage.ProjectToolbar.BBSButton.Visibility = Visibility.Visible;
                            ParentPage.ProjectToolbar.BBSButton.IsEnabled = true;
                            ParentPage.ProjectToolbar.DeleteButton.IsEnabled = true;
                            ParentPage.ProjectToolbar.CancelButton.IsEnabled = false;
                            ParentPage.ProjectToolbar.RefreshButton.IsEnabled = false;
                            ParentPage.CurrentProject = BaseInfoDataForm.CurrentItem as Proj_BaseInfo;
                            ParentPage.ProjectName = (BaseInfoDataForm.CurrentItem as Proj_BaseInfo).Name;
                            ParentPage.ProjectID = (BaseInfoDataForm.CurrentItem as Proj_BaseInfo).ProjectID;
                            ParentPage.ProjectGUID = (BaseInfoDataForm.CurrentItem as Proj_BaseInfo).TransationGUID;
                            ParentPage.ProjectStatusID = (BaseInfoDataForm.CurrentItem as Proj_BaseInfo).Status;
                            if ((BaseInfoDataForm.CurrentItem as Proj_BaseInfo).BBSFormID != null)
                            {
                                ParentPage.ForumID = (int)(BaseInfoDataForm.CurrentItem as Proj_BaseInfo).BBSFormID;
                            }
                            ParentPage.EnableTabItem();
                        }
                        else if (c.HasError)
                        {
                            ParentPage.ProjectBusyIndicator.IsBusy = false;
                            ErrorWindow.CreateNew(c.Error.InnerException);
                        }
                    }, null);
            }
            else
            {
                ParentPage.ProjectBusyIndicator.IsBusy = false;
            }
            SetFileBoxData();
        }

        public bool DeleteData()
        {
            bool isDeleted = false;
            if ((BaseInfoDataForm.CurrentItem as Proj_BaseInfo) != null)
            {
                Proj_BaseInfo selectItem = BaseInfoDataForm.CurrentItem as Proj_BaseInfo;
                if (selectItem.Status == (Int16)DataConfigModel.Instance.ProjectStatus["NotStart"].DatabaseValue ||
                    selectItem.SequenceNumber == string.Empty)
                {
                    MessageBoxResult result = MessageBox.Show(string.Format(PageStrings.ProjectListPage_DeleteingItem, selectItem.Name), OtherStrings.MessageBox_Title, MessageBoxButton.OKCancel);
                    if (result == MessageBoxResult.OK)
                    {
                        //调用存储过程删除一个项目,如果成功删除，则从数据集合中移除该项目
                        this._projectContext.DeleteProjectByID(selectItem.ProjectID, new List<int>(), c =>
                        {
                            if (c.IsComplete)
                            {
                                isDeleted = true;
                                //string strUri = string.Format("/Views/ProjectManagement/ProjectListPage.xaml" + "?ID={0}&Name={1}&Path={2}&Open={3}", ParentPage.ModuleID, ParentPage.Title, ParentPage.ProjectModulePath, ParentPage.AllowOpen);
                                //ParentPage.NavigationService.Navigate(new Uri((strUri), UriKind.Relative));
                                ParentPage.DialogResult = true;
                                
                            }
                        }, null);
                    }
                }
                else
                {
                    MessageBox.Show(PageStrings.ProjectListPage_RejectDelete, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                }
            }
            return isDeleted;
        }

        public void RefreshData()
        {
            var query = this._projectContext.Load(_projectContext.GetProjectInfoByIDQuery(_projectID), LoadBehavior.RefreshCurrent, false);
            query.Completed += new EventHandler(Query_Completed);
        }

        public void Release()
        {
            throw new NotImplementedException();
        }

        public void CancelEdit()
        {
            BaseInfoDataForm.CancelEdit();
        }

        public void StartProject()
        {
            string strUri = string.Format("/Views/ProjectManagement/ProjectInfoPage.xaml" + "?ID={0}&Name={1}&Path={2}&Open={3}&ProjectID={4}&ForumID={5}", ParentPage.ModuleID, ParentPage.Title, ParentPage.ProjectModulePath, ParentPage.AllowOpen, (BaseInfoDataForm.CurrentItem as Proj_BaseInfo).ProjectID, (BaseInfoDataForm.CurrentItem as Proj_BaseInfo).BBSFormID);
            //流程控制窗口
            _flowWindow = new FlowWindow(
                ParentPage.ModuleID + _moduleSubID, 
                true, 
                (BaseInfoDataForm.CurrentItem as Proj_BaseInfo).TransationGUID,
                (BaseInfoDataForm.CurrentItem as Proj_BaseInfo).ServiceTypeID, strUri);
            _flowWindow.Unloaded += new RoutedEventHandler(FlowWin_Unloaded);
            _flowWindow.Show();
        }

        public void SetFlowProject()
        {
            int status = (BaseInfoDataForm.CurrentItem as Proj_BaseInfo).Status;
            bool isAssignNode = false;
            //判断是否是分配节点
            if (ParentPage.ProjectFlowControl.ItemsSource.Count > 0)
            {
                int count = ParentPage.ProjectFlowControl.ItemsSource.Count;
                if (ParentPage.ProjectFlowControl.ItemsSource[count-1].NodeName.Contains(OtherStrings.AssginNode))
                {
                    isAssignNode = true;
                }
            }
            foreach (Proj_ReportInfo pr in ParentPage.ReportInfoControl._reportInfoList)
            {
                if (status == DataConfigModel.Instance.ProjectStatus["Process"].DatabaseValue && isAssignNode)
                {
                    if (pr.ServiceCampanyID == null ||
                        pr.SunServiceTypeID == null ||
                        pr.ReportType == null)
                    {
                        MessageBox.Show(PageStrings.ProjectInfoWindow_VerifyStatusReportinfo, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                        return;
                    }
                }
                if (status == DataConfigModel.Instance.ProjectStatus["Complete"].DatabaseValue)
                {
                    if (pr.TakenPerson == null ||
                        pr.TakenType == null ||
                        pr.PreventMark == null)
                    {
                        MessageBox.Show(PageStrings.ProjectInfoWindow_CompleteStatusReportinfo, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                        return;
                    }
                }
                if (status == DataConfigModel.Instance.ProjectStatus["Verify"].DatabaseValue)
                {
                    if (pr.ServiceCampanyID == null ||
                        pr.SunServiceTypeID == null ||
                        pr.ReportType == null ||
                        pr.AccountantLeader == null)
                    {
                        MessageBox.Show(PageStrings.ProjectInfoWindow_VerifyStatusReportinfo, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                        return;
                    }
                }
            }

            if (_totalRevieveAmount == 0.0 && status == DataConfigModel.Instance.ProjectStatus["Process"].DatabaseValue && !isAssignNode)
            {
                MessageBox.Show(PageStrings.ProjectInfoWindow_NoaddtheRecieveInfo, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                return;
            }

            string strUri = string.Format("/Views/ProjectManagement/ProjectInfoPage.xaml" + "?ID={0}&Name={1}&Path={2}&Open={3}&ProjectID={4}&ForumID={5}", ParentPage.ModuleID, ParentPage.Title, ParentPage.ProjectModulePath, ParentPage.AllowOpen, (BaseInfoDataForm.CurrentItem as Proj_BaseInfo).ProjectID, (BaseInfoDataForm.CurrentItem as Proj_BaseInfo).BBSFormID);
            //流程控制窗口
            _flowWindow = new FlowWindow(
                ParentPage.ModuleID + _moduleSubID,
                false,
                (BaseInfoDataForm.CurrentItem as Proj_BaseInfo).TransationGUID,
                (BaseInfoDataForm.CurrentItem as Proj_BaseInfo).ServiceTypeID,strUri);
            _flowWindow.Unloaded += new RoutedEventHandler(FlowWin_Unloaded);
            _flowWindow.Show();
        }
        #endregion

        #region 执行事件方法
        private void FlowWin_Unloaded(object sender, RoutedEventArgs e)
        {
            if ((sender as FlowWindow).IsSuccessStart)
            {
                ParentPage.ProjectToolbar.StartButton.Visibility = Visibility.Collapsed;
                
                //启动后更新项目ParentPage.ProjectFlowControl.Visibility = Visibility.Visible;编码和项目名称
                ParentPage.SetProjectInfoByTransationGUID((BaseInfoDataForm.CurrentItem as Proj_BaseInfo).TransationGUID);
                _isNewProject = false;
                SetCurrentFlowControl();
                //当启动成功，开启其他功能tab页面功能
                ParentPage.EnableTabItem();
                RefreshData();
            }
            else if ((sender as FlowWindow).IsSuccessGoto)
            {
                ParentPage.ProjectToolbar.GotoButton.Visibility = Visibility.Collapsed;
                ParentPage.SetProjectInfoByTransationGUID((BaseInfoDataForm.CurrentItem as Proj_BaseInfo).TransationGUID);
                ParentPage.ProjectFlowControl.Visibility = Visibility.Visible;
                SetCurrentFlowControl();
                RefreshData();
            }
            else if ((sender as FlowWindow).IsSuccessBack)
            {
                ParentPage.ProjectToolbar.GotoButton.Visibility = Visibility.Collapsed;
                ParentPage.SetProjectInfoByTransationGUID((BaseInfoDataForm.CurrentItem as Proj_BaseInfo).TransationGUID);
                ParentPage.ProjectFlowControl.Visibility = Visibility.Visible;
                SetCurrentFlowControl();
                RefreshData();
            }  
        }

        //流程跳转后重新载入界面
        private void ReLoadPage()
        {
            string strUri = string.Format("/Views/ProjectManagement/ProjectInfoPage.xaml" + "?ID={0}&Name={1}&Path={2}&Open={3}&ProjectID={4}&ForumID={5}", ParentPage.ModuleID, ParentPage.Title, ParentPage.ProjectModulePath, ParentPage.AllowOpen, (BaseInfoDataForm.CurrentItem as Proj_BaseInfo).ProjectID, (BaseInfoDataForm.CurrentItem as Proj_BaseInfo).BBSFormID);
            //ParentPage.NavigationService.Navigate(new Uri((strUri), UriKind.Relative));
        }

        private void Query_Completed(object sender, EventArgs e)
        {
            try
            {
                LoadOperation<Proj_BaseInfo> result = (LoadOperation<Proj_BaseInfo>)sender;
                if (result.IsComplete && result.TotalEntityCount > 0)
                {
                    Proj_BaseInfo projecInfo = new Proj_BaseInfo();
                    projecInfo = result.Entities.SingleOrDefault();
                    projecInfo.Status = ParentPage.ProjectStatusID;
                    BaseInfoDataForm.CurrentItem = projecInfo;
                    ParentPage.CurrentProject = projecInfo;
                    _cdc.Load(_cdc.GetContract_ReceiveableQuery().Where(c=>c.ContractID == projecInfo.ContractID), LoadBehavior.RefreshCurrent,
                        s=>
                            {
                                if (s.Entities.Count() > 0)
                                {
                                    _totalRevieveAmount += (double)s.Entities.Sum(c => c.Amount).GetValueOrDefault();
                                }
                            },null);
                    
                    SetCurrentFlowControl();
                    if (BaseInfoDataForm.CurrentItem != null && _modulePath !=null)
                        myFileBox.Directory = Path.Combine(this._modulePath, (BaseInfoDataForm.CurrentItem as Proj_BaseInfo).ProjectID.ToString());
                    //项目为开始状态并且当前用户为创建用户可以启动
                    if (projecInfo.Status ==
                            DataConfigModel.Instance.ProjectStatus["NotStart"].DatabaseValue &&
                        (BaseInfoDataForm.CurrentItem as Proj_BaseInfo).CreateUserID ==
                            WebContext.Current.User.UserID || WebContext.Current.User.isProjectChangeUser)
                    {
                        ParentPage.ProjectToolbar.StartButton.Visibility = Visibility.Visible;
                    }
                    else
                    {
                        ParentPage.ProjectToolbar.StartButton.Visibility = Visibility.Collapsed;
                    }
                    ParentPage.CurrentProject = BaseInfoDataForm.CurrentItem as Proj_BaseInfo;
                    //设置工具按钮的工作状态
                    SetToolbarStatus((BaseInfoDataForm.CurrentItem as Proj_BaseInfo).Status);
                }
                else if (result.HasError)
                {
                    ErrorWindow.CreateNew(result.Error.InnerException);
                }
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex);
            }
        }

        private void OrganizationComboBox_SelectItemEvent(object sender, EventArgs e)
        {
            if ((sender as ComboBoxTree).SelectedItem !=null)
                (BaseInfoDataForm.CurrentItem as Proj_BaseInfo).OrganizationID = 
                    ((sender as ComboBoxTree).SelectedItem as Sys_Organization).OrganizationID;
        }

        //private void ContractComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        //{
        //    if ((sender as SageLightComboBox).SelectedItem != null && (sender as SageLightComboBox).SelectedIndex != 0)
        //    {
        //        spGetContract_BaseInfoByCondition_Result item = (sender as SageLightComboBox).SelectedItem as spGetContract_BaseInfoByCondition_Result;
        //        GetCurrentCustomer(item.Customers, true);
        //        GetCurrentCustomer(item.ServiceOrganization, false);
        //    }
        //}

        private void SelectedButton_Click(object sender, RoutedEventArgs e)
        {
            MultiSelectWindow userMSW;
            Proj_BaseInfo tempProject = BaseInfoDataForm.CurrentItem as Proj_BaseInfo;
            if (tempProject.AssistantUserIDs != null)
            {
                string[] ids = tempProject.AssistantUserIDs.Split(',');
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
                    (BaseInfoDataForm.CurrentItem as Proj_BaseInfo).AssistantUserIDs = tempmsw.ItemsToString(tempmsw.ItemStatusList);
                }
            };
            userMSW.Show();
        }
        #endregion

        #region 数据列表转换逗号分隔字符串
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

        private string ItemsToString(ObservableCollection<MultiSelectItemStatus> items, bool isGetName, string result = "")
        {
            foreach (MultiSelectItemStatus tempis in items)
            {
                if (tempis.Children != null)
                {
                    if (tempis.Children.Count > 0)
                    {
                        result = ItemsToString(tempis.Children, isGetName);
                    }
                }
                if (tempis.IsSelected == true)
                {
                    //判断是否需要转换用户名还是用户ID
                    string tempstr = string.Empty;
                    if (isGetName)
                    {
                        tempstr = tempis.Name;
                    }
                    else
                    {
                        tempstr = tempis.ID.ToString();
                    }
                    if (!result.Equals(""))
                    {
                        result = result + "," + tempstr.ToString();
                    }
                    else
                    {
                        result = tempstr.ToString();
                    }
                }
            }
            return result;
        }
        #endregion
        #region 弹框选择
        //选择合同
        private void ModifyContractButton_Click(object sender, RoutedEventArgs e)
        {
            ContractSelectedItem();
        }
        private void ContractSelectedItem()
        {
            string[] idArray = new string[] { };
            TextBox text = (TextBox)BaseInfoDataForm.FindNameInContent("ContractTextBox");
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
            Proj_BaseInfo tempcb = BaseInfoDataForm.CurrentItem as Proj_BaseInfo;
            TextBox text = (TextBox)BaseInfoDataForm.FindNameInContent("ContractTextBox");
            Button viewBtn = (Button)BaseInfoDataForm.FindNameInContent("ViewContractButton");
            TextBox text1 = (TextBox)BaseInfoDataForm.FindNameInContent("ChannelTextBox");
            TextBox text2 = (TextBox)BaseInfoDataForm.FindNameInContent("SalesTextBox");

            if (text != null && list.Count > 0)
            {
                foreach (spGetContract_BaseInfoByCondition_Result result in list)
                {
                    tempcb.ContractID = result.ContractID;
                    text.Text = result.NameWithNumber;
                    //加载客户信息
                    GetCurrentCustomer(result.Customers, true);
                    GetCurrentCustomer(result.ServiceOrganization, false);
                    tempcb.ChannelID = result.ChannelID;
                    tempcb.SalesUserID = int.Parse(result.SalesUserID);
                    text1.Text = result.ChannelName;
                    text2.Text = result.SalesName;
                }
            }
        }
        //选择渠道
        private void ModifyChannelButton_Click(object sender, RoutedEventArgs e)
        {
            ChannelSelectedItem();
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
            Proj_BaseInfo tempcb = BaseInfoDataForm.CurrentItem as Proj_BaseInfo;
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
        #endregion

        private void CustomerListBox_MouseLeftButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            int id = ((sender as ListBox).SelectedItem as spGetCust_OrganizationByCondition_Result).CustID;
            CustomerWindow custWin = new CustomerWindow(DataConfigModel.Instance.ModuleIDByPage["CustomerPage"],
                ((sender as ListBox).SelectedItem as spGetCust_OrganizationByCondition_Result).Name,
                "/Customer/Customer", false, id, -2);
            custWin.IsEditor = ((sender as ListBox).SelectedItem as spGetCust_OrganizationByCondition_Result).IsEditor == 1?true:false;
            custWin.Show();
        }

        private void ViewContractButton_Click(object sender, RoutedEventArgs e)
        {
            Button view = sender as Button;
            if (view != null)
            {
                if (view.Tag != null)
                {
                    ContractWindow window = new ContractWindow(DataConfigModel.Instance.ModuleIDByPage["ContractPage"],
                        ((TextBox)BaseInfoDataForm.FindNameInContent("ContractTextBox")).Text, "/Customer/Contract", false, 
                        int.Parse(view.Tag.ToString()), 0, 0, string.Empty);
                    //window.IsEditor=
                    window.Show();
                }
            }
        }
        
    }
}
