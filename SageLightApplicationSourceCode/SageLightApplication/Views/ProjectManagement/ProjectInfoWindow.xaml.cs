using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Navigation;
using SageLightApplication.Lib.Helper;
using SageLightApplication.Helpers;
using SageLightApplication.Web.Services;
using SageLightApplication.Web.Models;
using System.ComponentModel;
using System.ServiceModel.DomainServices.Client;
using System.Collections;
using SageLightApplication.Windows;
using System.Collections.ObjectModel;
using SageLightApplication.Models;
using System.Collections.Generic;
using SageLightApplication.Lib.Definitions;
using System.Text;
using System.Windows.Browser;
using SageLightApplication.Assets.Resources;
using SageLightApplication.Controls;
using System.Windows.Data;

namespace SageLightApplication.Views.ProjectManagement
{
    public partial class ProjectInfoWindow : ChildWindow,INotifyPropertyChanged
    {
        #region 属性设置
        public string ModuleID = string.Empty;
        private string _projectModulePath = string.Empty;
        public string ProjectModulePath
        {
            get { return _projectModulePath; }
            set { _projectModulePath = value; }
        }
        public Proj_BaseInfo CurrentProject = new Proj_BaseInfo();
        private int _projectID = 0;
        public int ProjectID
        {
            get { return _projectID; }
            set { _projectID = value; }
        }
        private bool _allowOpen = false;
        public bool AllowOpen
        {
            get { return _allowOpen; }
            set { _allowOpen = value; }
        }
        private IProjectControl _currentTabControl;
        private ProjectDomainContext _projectContext = new ProjectDomainContext();
        private FlowDomainContext _flowContext = new FlowDomainContext();
        private SystemDomainContext _sdc = new SystemDomainContext();
        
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
            set { 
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

        private int _forumID;
        public int ForumID
        {
            get { return _forumID; }
            set { _forumID = value; }
        }

        private Int16 _projectStatusID;
        public System.Int16 ProjectStatusID
        {
            get { return _projectStatusID; }
            set { _projectStatusID = value; }
        }

       #endregion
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
        #region 初始化页面
        //_moduleID, Title, _modulePath, _allowOpen, (sender as HyperlinkButton).Tag.ToString(), (ProjectGrid.SelectedItem as spGetProjectListByCondition_Result).BBSFormID);
        public ProjectInfoWindow(string moduleID, string name, string path, bool isOpen, int projectID, int forumID,int contractID,int channelID,int salesUserID)
        {
            InitializeComponent();
            ProjectToolbar.CollapsedAllButton();
            ProjectToolbar.ToolbarAction +=new Controls.Toolbar.ToolbarClick(ProjectToolbar_ToolbarAction);
            //初始ProjectToolbar，保存按钮为禁用状态
            ProjectToolbar.SaveButton.IsEnabled = false;
            this.DataContext = this;
            BasicInfoControl.ParentPage = this;
            ReportInfoControl.ParentPage = this;
            SerivceProjectControl.ParentPage = this;
            ModuleID = moduleID;
            _projectModulePath = path;
            _allowOpen = isOpen;
            _projectID = projectID;
            _forumID = forumID;
            ContractID = contractID;
            ChannelID = channelID;
            SalesUserID = salesUserID;
        }

        public void ModifyButton_Click(object sender, RoutedEventArgs e)
        {
            ProjectToolbar.SaveButton.IsEnabled = true;
        }

        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            this._currentTabControl = (IProjectControl)BasicInfoControl;
            SetProjectID();
            SetProjectInfo();
            BasicInfoControl.ContractID = this.ContractID;
            BasicInfoControl.ChannelID = this.ChannelID;
            BasicInfoControl.SalesUserID = this.SalesUserID;
        }

        //当用户新建项目时候，禁止使用其它tab页
        public void DiableTabItem()
        {
            ReportInfoTabItem.IsEnabled = false;
            FlowTabItem.IsEnabled = false;
            SummaryTabItem.IsEnabled = false;
            RelateProjectTabItem.IsEnabled = false;
        }

        //当用户新建项目时候，禁止使用其它tab页
        public void EnableTabItem()
        {
            ReportInfoTabItem.IsEnabled = true;
            FlowTabItem.IsEnabled = true;
            SummaryTabItem.IsEnabled = true;
            RelateProjectTabItem.IsEnabled = true;
        }
        #endregion

        #region 设置页面内容
        private void SetToolbarPermission()
        {
            ProjectToolbar.CollapsedAllButton();
            if (WebContext.Current.User.isSupperUser)
            {
                ProjectToolbar.CreateButton.Visibility = System.Windows.Visibility.Visible;
                ProjectToolbar.SaveButton.Visibility = System.Windows.Visibility.Visible;
                ProjectToolbar.DeleteButton.Visibility = System.Windows.Visibility.Visible;
                ProjectToolbar.ModifyButton.Visibility = System.Windows.Visibility.Visible;
            }
            else
            {
                bool[] _userPermissions = GetUserPermission.GetModulePermission(ModuleID + _currentTabControl.ModuleSubID);
                if (_userPermissions[1])
                {
                    //有新增权限
                    ProjectToolbar.CreateButton.Visibility = System.Windows.Visibility.Visible;
                    ProjectToolbar.SaveButton.Visibility = System.Windows.Visibility.Visible;
                }
                if (_userPermissions[2])
                {
                    //有修改权限
                    ProjectToolbar.ModifyButton.Visibility = System.Windows.Visibility.Visible;
                    ProjectToolbar.SaveButton.Visibility = System.Windows.Visibility.Visible;
                }
                if (_userPermissions[3])
                {
                    //有删除权限
                    ProjectToolbar.DeleteButton.Visibility = System.Windows.Visibility.Visible;
                }            
            }
            ProjectToolbar.RefreshButton.Visibility = Visibility.Visible;
            ProjectToolbar.CancelButton.Visibility = Visibility.Visible;
            if (ProjectTabControl.SelectedItem == BasicInfoTabItem)
            {
                ProjectToolbar.CreateButton.Visibility = Visibility.Collapsed;
            }
        }

        //设置当前用户的权限，此权限设置完毕后，在进行模块的权限控制
        private void SetCurrentUserControl()
        {
            _flowContext.GetDealFlowByTransationGUID(_projectGUID,
                 c =>
                 {
                     string currentUser = WebContext.Current.User.UserID + ",";
                     string dealUser = string.Empty;
                     if (c.Value != null)
                     {
                         dealUser = c.Value.ToDoUser + ",";
                     }
                     //根据模块权限设置工具栏
                     SetToolbarPermission();
                     if ((!dealUser.Contains(currentUser) && !WebContext.Current.User.isProjectChangeUser) && 
                         DataConfigModel.Instance.ProjectStatus["NotStart"].DatabaseValue != _projectStatusID)
                     {
                         //无新增权限
                         ProjectToolbar.CreateButton.Visibility = System.Windows.Visibility.Collapsed;
                         ProjectToolbar.SaveButton.Visibility = System.Windows.Visibility.Collapsed;
                         //无修改权限
                         ProjectToolbar.ModifyButton.Visibility = System.Windows.Visibility.Collapsed;
                         ProjectToolbar.SaveButton.Visibility = System.Windows.Visibility.Collapsed;
                         //无删除权限
                         ProjectToolbar.DeleteButton.Visibility = System.Windows.Visibility.Collapsed;
                     }

                     if (_projectStatusID == DataConfigModel.Instance.ProjectStatus["NotStart"].DatabaseValue &&
                         CurrentProject.CreateUserID == WebContext.Current.User.UserID)
                     {
                         ProjectToolbar.StartButton.Visibility = Visibility.Visible;
                     }

                     if (dealUser.Contains(currentUser) || WebContext.Current.User.isProjectChangeUser)
                     {
                         //当前处理人和超级管理员可以流转
                         if (_currentTabControl is BasicInfoControl)
                         {                         
                             ProjectToolbar.GotoButton.Visibility = Visibility.Visible;
                         }
                         //设置基本信息文件管理
                         BasicInfoControl.myFileBox.AllowAllOperation();
                         //设置报告修改文件管理
                         if (DataConfigModel.Instance.ProjectStatus["Process"].DatabaseValue == _projectStatusID
                             || DataConfigModel.Instance.ProjectStatus["Verify"].DatabaseValue == _projectStatusID)
                         {
                             ReportInfoControl.ReportFileBox.AllowAllOperation();
                         }
                         else
                         {
                             ReportInfoControl.ReportFileBox.DisableAllOperation();
                             ReportInfoControl.ReportFileBox.AllowDownFile();
                             ReportInfoControl.ReportFileBox.AllowUploadFile();
                         }
                     }
                     else
                     {
                         //设置基本信息文件管理
                         BasicInfoControl.myFileBox.DisableAllOperation();
                         BasicInfoControl.myFileBox.AllowDownFile();
                         BasicInfoControl.myFileBox.AllowUploadFile();
                         ReportInfoControl.ReportFileBox.DisableAllOperation();
                         ReportInfoControl.ReportFileBox.AllowDownFile();
                         ReportInfoControl.ReportFileBox.AllowUploadFile();
                     }
                     //项目创建后可以访问BBS
                     ProjectToolbar.BBSButton.Visibility = Visibility.Visible;
                 }, null);
        }

        private void SetProjectInfo()
        { 
            var query = this._projectContext.Load(this._projectContext.GetViewProjectInfoByIDQuery(_projectID), LoadBehavior.RefreshCurrent,false);
            query.Completed +=new EventHandler(Query_Completed);              
        }

        public void SetProjectInfoByTransationGUID(string transationGUID)
        {
            var query = this._projectContext.Load(this._projectContext.GetViewProjectInfoByGUIDQuery(transationGUID), LoadBehavior.RefreshCurrent, false);
            query.Completed += new EventHandler(Query_Completed);
        }

        public void SetFlowControlData(string guid)
        {
            ProjectFlowControl.GetFlowListByTransationGUID(guid);
        }

        public void SetProjectID()
        {
            if (_currentTabControl == null) return;
            ((IProjectControl)_currentTabControl).ProjectID = this._projectID;
        }

        #endregion

        #region 页面事件处理
        //Toolbar菜单选择处理
        private void ProjectToolbar_ToolbarAction(object sender, ToolbarEventArgs e)
        {
            switch (e.ToolbarAction)
            {
                case Lib.Definitions.Constants.ToolbarAction.Create:
                    if (_currentTabControl is BasicInfoControl)
                    {
                        //string strUri = string.Format("/Views/ProjectManagement/ProjectInfoPage.xaml" + "?ID={0}&Name={1}&Path={2}&Open={3}", ModuleID, Title, _projectModulePath, _allowOpen);
                        //this.NavigationService.Navigate(new Uri((strUri), UriKind.Relative));
                    }
                    else
                    {
                        this._currentTabControl.CreateData();
                    }
                    break;
                case Lib.Definitions.Constants.ToolbarAction.Modify:
                    _currentTabControl.ModifyData();
                    ProjectToolbar.SaveButton.IsEnabled = true;
                    ProjectToolbar.RefreshButton.IsEnabled = false;
                    break;
                case Lib.Definitions.Constants.ToolbarAction.Save:
                    _currentTabControl.SaveData();
                    ProjectToolbar.SaveButton.IsEnabled = false;
                    ProjectToolbar.RefreshButton.IsEnabled = true;
                    break;
                case Lib.Definitions.Constants.ToolbarAction.Delete:
                    _currentTabControl.DeleteData();
                    break;
                case Lib.Definitions.Constants.ToolbarAction.Back:
                    break;
                case Lib.Definitions.Constants.ToolbarAction.Refresh:            
                    _currentTabControl.RefreshData();
                    break;
                case Lib.Definitions.Constants.ToolbarAction.Start:
                    _currentTabControl.StartProject();
                    break;
                case Lib.Definitions.Constants.ToolbarAction.Goto:
                    _currentTabControl.SetFlowProject();
                    break;
                case Lib.Definitions.Constants.ToolbarAction.BBS:
                    SetBBSDialog();
                    break;
                case Lib.Definitions.Constants.ToolbarAction.Cancel:
                    _currentTabControl.CancelEdit();
                    ProjectToolbar.CancelButton.IsEnabled = false;
                    ProjectToolbar.SaveButton.IsEnabled = false;
                    ProjectToolbar.RefreshButton.IsEnabled = true;
                    break;
                default:
                    break;
            }
        }

        //TabContrl选择操作
        private void ProjectTabControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
          
            if (ProjectTabControl == null) return;
            if (ProjectTabControl.SelectedItem == BasicInfoTabItem)
            {
                //基本信息
                SetToolBarEnabled(true);
                ProjectToolbar.SaveButton.IsEnabled = false;
                _currentTabControl = (IProjectControl)BasicInfoControl;
            }
            else if (ProjectTabControl.SelectedItem == ReportInfoTabItem)
            {
                //报告信息
                SetToolBarEnabled(true);
                _currentTabControl = (IProjectControl)ReportInfoControl;
                if (_projectNumber != null)
                {
                    ReportInfoControl.ProjectNumber = _projectNumber;
                }
            }
            else if (ProjectTabControl.SelectedItem == SummaryTabItem)
            {
                //总结信息
                SetToolBarEnabled(false);
            }
            else if (ProjectTabControl.SelectedItem == FlowTabItem)
            {
                //流程明细
                SetToolBarEnabled(false);
            }
            else if (ProjectTabControl.SelectedItem == RelateProjectTabItem)
            {
                //关联项目
                SetToolBarEnabled(false);
            }

            SetProjectID();
            SetCurrentUserControl();            
        }

        private void SetToolBarEnabled(bool isEnable)
        {
            this.ProjectToolbar.BBSButton.Visibility = Visibility.Collapsed;
            ProjectToolbar.CreateButton.IsEnabled = isEnable;
            ProjectToolbar.ModifyButton.IsEnabled = isEnable;
            ProjectToolbar.DeleteButton.IsEnabled = isEnable;
            ProjectToolbar.SaveButton.IsEnabled = isEnable;
            ProjectToolbar.RefreshButton.IsEnabled = true;        
        }
        private void SetBBSDialog()
        {
            Proj_BaseInfo pb = BasicInfoControl.BaseInfoDataForm.CurrentItem as Proj_BaseInfo;
            if (pb != null)
            {
                _sdc.GetMessageBoardCount(int.Parse(ModuleID), pb.ProjectID, lo =>
                {
                    if (lo.IsComplete)
                    {
                        _projectContext.GetProjectNumber(pb.ProjectID, lo1 => {
                            if (lo1.IsComplete)
                            {
                                MessageBoard window = new MessageBoard();
                                window.Title = lo1.Value;
                                window.ProjectNumber = lo1.Value;
                                window.ModuleID = int.Parse(this.ModuleID);
                                window.ModuleItemID = pb.ProjectID;
                                window.ProjectName = pb.Name;
                                window.Show();
                            }
                        }, null);
                    }
                }, null);
            }
        }
        private void Query_Completed(object sender,EventArgs e)
        {
            try
            {
                LoadOperation<viewProjectInfo> result = (LoadOperation<viewProjectInfo>)sender;
                if (result.IsComplete)
                {
                    IEnumerator ie = result.Entities.GetEnumerator();
                    while(ie.MoveNext())
                    {
                        this.ProjectName = (ie.Current as viewProjectInfo).ProjectName;
                        this.ProjectNumber = (ie.Current as viewProjectInfo).ProjectNumber;
                        this.ProjectStatus = (ie.Current as viewProjectInfo).ProjectStatus;
                        this.Title = this.ProjectNumber;
                        //设置流程控件数据
                        SetFlowControlData((ie.Current as viewProjectInfo).TransationGUID);
                        _projectGUID = (ie.Current as viewProjectInfo).TransationGUID;
                        _projectStatusID = (ie.Current as viewProjectInfo).Status;
                        if (DataConfigModel.Instance.ProjectStatus["NotStart"].DatabaseValue == _projectStatusID)
                        {
                            //DiableTabItem();
                        }
                        //设置当前用户权限
                        SetCurrentUserControl();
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

        //加载流程详细信息tab页
        private void FlowDetailInfo_Loaded(object sender, RoutedEventArgs e)
        {
            FlowDetailInfo.InitializeData(_projectGUID);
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
