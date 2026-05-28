using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;
using System.Windows.Data;
using SageLightApplication.Web.Models;
using SageLightApplication.Web.Services;
using System.ServiceModel.DomainServices.Client;
using System.Collections.ObjectModel;
using SageLightApplication.Models;
using SageLightApplication.Assets.Resources;
using System.IO;
using SageLightApplication.Helpers;
using SageLightApplication.Controls;
using SageLightApplication.Lib.Helper;
using SageLightApplication.Windows;
using System.Linq;

namespace SageLightApplication.Views.ProjectManagement
{
    public partial class ReportHistoryControl : UserControl, IProjectControl
    {
        #region 属性设置
        private FlowDomainContext _flowContext = new FlowDomainContext();
        private ProjectDomainContext _projContext = new ProjectDomainContext();
        public ProjectInfoWindow ParentPage { get; set; }
        private ProjectDomainContext _projectContext = new ProjectDomainContext();
        public PagedCollectionView ReportCollectionView { get; set; }
        public ObservableCollection<Proj_SignReport> _reportInfoList =
            new ObservableCollection<Proj_SignReport>();
        private FlowWindow _flowWindow;
        private string _projectNumber;
        private string _modulePath;
        private int _reportTempID = 0;
        private bool isModifyCreate = false;

        public int ReportID
        {
            get { return _reportTempID; }
            set { _reportTempID = value; }
        }

        public string ProjectNumber
        {
            get { return _projectNumber; }
            set { _projectNumber = value; }
        }

        private string _transationGUID;

        public string TransationGUID
        {
            get { return _transationGUID; }
            set { _transationGUID = value; }
        }

        public int SignReprotID { get; set; }
        public Proj_SignReport ProjSignReprot { get; set; }
        #endregion

        #region 构造函数初始化数据
        public ReportHistoryControl()
        {
            InitializeComponent();
            HistoryToolbar.ToolbarAction += new Controls.Toolbar.ToolbarClick(HistoryToolbar_ToolbarAction);
        }

        private void SetModulePath()
        {
            Sys_Module sm = GetSystemModule.GetModuleByModuleID(ParentPage.ModuleID + this._moduleSubID);
            if (sm != null)
            {
                this._modulePath = sm.FilePath;
            }
        }

        private void SetToolbarPermission()
        {
            HistoryToolbar.CollapsedAllButton();
            if (WebContext.Current.User.isSupperUser)
            {
                //超级角色
                //HistoryToolbar.CreateButton.Visibility = System.Windows.Visibility.Visible;
                HistoryToolbar.ModifyButton.Visibility = System.Windows.Visibility.Visible;
                HistoryToolbar.SaveButton.Visibility = System.Windows.Visibility.Visible;
                //HistoryToolbar.DeleteButton.Visibility = System.Windows.Visibility.Visible;
            } 
            else
            {
                //普通角色
                bool[] _userPermissions = GetUserPermission.GetModulePermission(ParentPage.ModuleID + _moduleSubID);
                if (_userPermissions[1] )
                {
                    //有新增权限
                    //HistoryToolbar.CreateButton.Visibility = System.Windows.Visibility.Visible;
                    HistoryToolbar.SaveButton.Visibility = System.Windows.Visibility.Visible;
                }
                if (_userPermissions[2])
                {
                    //有修改权限
                    HistoryToolbar.ModifyButton.Visibility = System.Windows.Visibility.Visible;
                    HistoryToolbar.SaveButton.Visibility = System.Windows.Visibility.Visible;
                }
                if (_userPermissions[3])
                {
                    //有删除权限
                    HistoryToolbar.DeleteButton.Visibility = System.Windows.Visibility.Visible;
                }
            }
            HistoryToolbar.SaveButton.IsEnabled = false;
        }

        //设置当前用户的权限，此权限设置完毕后，在进行模块的权限控制
        private void SetCurrentUserControl()
        {
            _flowContext.GetDealFlowByTransationGUID((HistoryDataForm.CurrentItem as Proj_SignReport).TransationGUID,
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
                     // 
                     if ((!dealUser.Contains(currentUser) && !WebContext.Current.User.isProjectChangeUser && !isModifyCreate) &&
                         DataConfigModel.Instance.ProjectStatus["NotStart"].DatabaseValue !=
                         ProjSignReprot.Status)
                     {
                         //无新增权限
                         HistoryToolbar.CreateButton.Visibility = System.Windows.Visibility.Collapsed;
                         HistoryToolbar.SaveButton.Visibility = System.Windows.Visibility.Collapsed;
                         //无修改权限
                         HistoryToolbar.ModifyButton.Visibility = System.Windows.Visibility.Collapsed;
                         HistoryToolbar.SaveButton.Visibility = System.Windows.Visibility.Collapsed;
                         //无删除权限
                         HistoryToolbar.DeleteButton.Visibility = System.Windows.Visibility.Collapsed;
                     }

                     if (dealUser.Contains(currentUser) || WebContext.Current.User.isProjectChangeUser)
                     {
                         //设置报告修改文件管理
                         if (DataConfigModel.Instance.ProjectStatus["Process"].DatabaseValue ==
                             ProjSignReprot.Status
                             || DataConfigModel.Instance.ProjectStatus["Verify"].DatabaseValue == (HistoryDataForm.CurrentItem as Proj_SignReport).Status)
                         {
                             ReportFileBox.AllowAllOperation();
                         }
                         else
                         {
                             ReportFileBox.DisableAllOperation();
                             ReportFileBox.AllowDownFile();
                             ReportFileBox.AllowUploadFile();
                         }
                     }
                     else
                     {
                         ReportFileBox.DisableAllOperation();
                         ReportFileBox.AllowDownFile();
                         ReportFileBox.AllowUploadFile();
                     }
                     //设置流程控制按钮
                     GetReportStatus(dealUser.Contains(currentUser));
                     ReportFlowControl.GetFlowListByTransationGUID((HistoryDataForm.CurrentItem as Proj_SignReport).TransationGUID);
                 }, null);
        }

        //重新获得报告的状态
        private void GetReportStatus(bool isCurrentUser)
        {
            _projContext.GetReportInfoByTransationGUID((HistoryDataForm.CurrentItem as Proj_SignReport).TransationGUID,
                 c =>
                 {
                     if (c.Value != null)
                     {
                         //如果当前用户为报告的创建人，允许开始报告修改流程
                         if (DataConfigModel.Instance.ProjectStatus["NotStart"].DatabaseValue ==
                             c.Value.Status /*&&
                         WebContext.Current.User.UserID == c.Value.CreateUserID*/)
                         {
                             HistoryToolbar.StartButton.Visibility = Visibility.Visible;
                         }
                         //如果当前是处理用户
                         if (DataConfigModel.Instance.ProjectStatus["NotStart"].DatabaseValue !=
                             c.Value.Status &&
                             isCurrentUser)
                         {
                             HistoryToolbar.GotoButton.Visibility = Visibility.Visible;
                         }
                     }
                     else
                     {
                         HistoryToolbar.StartButton.Visibility = Visibility.Visible;
                     }
                 }, null);
        }
        #endregion

        #region 实现接口IProjectControl
        private string _moduleSubID = "003";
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
            Proj_SignReport report = new Proj_SignReport();
            _reportInfoList.Add(report);
            HistoryDataForm.CurrentIndex = _reportInfoList.Count - 1;
            HistoryDataForm.CurrentItem = report;
            HistoryDataForm.BeginEdit();
            HistoryToolbar.SaveButton.IsEnabled = true;
            SetToolbarPermission();
            HistoryToolbar.SaveButton.IsEnabled = true;
            HistoryToolbar.ModifyButton.IsEnabled = true;
            ReportFileBox.Visibility = Visibility.Collapsed;
        }

        public void ModifyData()
        {
            if (HistoryDataForm.CurrentItem != null)
            {
                HistoryDataForm.BeginEdit();
                HistoryToolbar.SaveButton.IsEnabled = true;
            }
            HistoryToolbar.SaveButton.IsEnabled = true;
        }

        public void SaveData()
        {
            HistoryToolbar.SaveButton.IsEnabled = false;
            ParentPage.ProjectBusyIndicator.IsBusy = true;
            if ((HistoryDataForm.CurrentItem as Proj_SignReport).SignReportID == 0)
            {
                //新增报告修改信息
                (HistoryDataForm.CurrentItem as Proj_SignReport).ReportID = _reportTempID;
                (HistoryDataForm.CurrentItem as Proj_SignReport).CreateUserID = WebContext.Current.User.UserID;
                (HistoryDataForm.CurrentItem as Proj_SignReport).TransationGUID = Guid.NewGuid().ToString();
                (HistoryDataForm.CurrentItem as Proj_SignReport).Status = (short)DataConfigModel.Instance.ProjectStatus["NotStart"].DatabaseValue;
                if ((HistoryDataForm.CurrentItem as Proj_SignReport).CreateTime == null)
                {
                    (HistoryDataForm.CurrentItem as Proj_SignReport).CreateTime = DateTime.Now;
                }
                _projectContext.Proj_SignReports.Add(HistoryDataForm.CurrentItem as Proj_SignReport);
            }
            HistoryDataForm.CommitEdit();
            if (HistoryDataForm.ValidateItem())
            {
                _projectContext.SubmitChanges(c =>
                {
                    if (c.IsComplete && !c.HasError)
                    {
                        ReportFileBox.Visibility = Visibility.Visible;
                        ReportFileBox.Directory = System.IO.Path.Combine(this._modulePath, (HistoryDataForm.CurrentItem as Proj_SignReport).SignReportID.ToString());
                        ParentPage.ProjectBusyIndicator.IsBusy = false;
                        MessageBox.Show(PageStrings.Reportpage_SaveSuccess, OtherStrings.MessageBox_Title, MessageBoxButton.OK);                    
                        SetCurrentUserControl();
                    }
                    else if (c.HasError)
                    {
                        ParentPage.ProjectBusyIndicator.IsBusy = false;
                        ErrorWindow.CreateNew(c.Error.InnerException);
                    }
                }, null);
            }
        }

        public bool DeleteData()
        {
            bool isDeleted = false;           
            if ((HistoryDataForm.CurrentItem as Proj_SignReport).SignReportID != 0)
            {
                ParentPage.ProjectBusyIndicator.IsBusy = true;
                _projectContext.Proj_SignReports.Remove(HistoryDataForm.CurrentItem as Proj_SignReport);
                _projectContext.SubmitChanges(c =>
                {
                    if (c.IsComplete)
                    {
                        ParentPage.ProjectBusyIndicator.IsBusy = false;
                        isDeleted = true;
                        MessageBox.Show(PageStrings.Reportpage_DeleteSuccess, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                        ReportCollectionView.Remove(HistoryDataForm.CurrentItem as Proj_SignReport);
                    }
                    else if (c.HasError)
                    {
                        ParentPage.ProjectBusyIndicator.IsBusy = false;
                        ErrorWindow.CreateNew(c.Error.InnerException);
                    }
                }, null);
            }
            return isDeleted;
        }

        public void RefreshData()
        {
            ProjSignReprot = HistoryDataForm.CurrentItem as Proj_SignReport;
            SetReportHistoryData();
        }

        public void Release()
        {
            throw new NotImplementedException();
        }

        public void CancelEdit()
        {
            HistoryDataForm.CancelEdit();
        }

        public void StartProject()
        {
            string strUri = string.Format("/Views/ProjectManagement/ReportHistoryWindow.xaml" + "?ID={0}&Name={1}&Path={2}&Open={3}&ProjectID={4}&ForumID={5}", ParentPage.ModuleID, ParentPage.Title, ParentPage.ProjectModulePath, "true", ParentPage.ProjectID, 0);
            //流程控制窗口
            _flowWindow = new FlowWindow(
                ParentPage.ModuleID + _moduleSubID,
                true,
                (HistoryDataForm.CurrentItem as Proj_SignReport).TransationGUID, strUri);
            _flowWindow.Unloaded += new RoutedEventHandler(FlowWin_Unloaded);
            _flowWindow.Show();
        }

        public void SetFlowProject()
        {
            string strUri = string.Format("/Views/ProjectManagement/ReportHistoryWindow.xaml" + "?ID={0}&Name={1}&Path={2}&Open={3}&ProjectID={4}&ForumID={5}", ParentPage.ModuleID, ParentPage.Title, ParentPage.ProjectModulePath, "true", ParentPage.ProjectID,0);
            //流程控制窗口
            _flowWindow = new FlowWindow(
                ParentPage.ModuleID + _moduleSubID,
                false,
                (HistoryDataForm.CurrentItem as Proj_SignReport).TransationGUID, strUri);
            _flowWindow.Unloaded += new RoutedEventHandler(FlowWin_Unloaded);
            _flowWindow.Show();
        }

        public void SetReportHistoryData()
        {
                _projContext.Load(_projContext.GetProj_SignReportQuery().Where(c => c.SignReportID == ProjSignReprot.SignReportID),
                    s =>
                    {
                            if (!s.HasError && s.Entities.Count() > 0)
                            {
                                HistoryDataForm.CurrentItem = s.Entities.FirstOrDefault();
                                ProjSignReprot = s.Entities.FirstOrDefault();
                                if ((HistoryDataForm.CurrentItem as Proj_SignReport).SignReportID != 0)
                                    ReportFileBox.Directory = System.IO.Path.Combine(this._modulePath, (HistoryDataForm.CurrentItem as Proj_SignReport).SignReportID.ToString());
                                SetCurrentUserControl();
                            }
                        }, null);
        }
        #endregion

        #region 事件处理

        //Toolbar菜单选择处理
        private void HistoryToolbar_ToolbarAction(object sender, ToolbarEventArgs e)
        {
            if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Create)
            {
                CreateData();
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Modify)
            {
                ModifyData();
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Save)
            {
                SaveData();
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Delete)
            {
                DeleteData();
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Refresh)
            {
                //Todo:Refresh current data
                RefreshData();
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Start)
            {
                StartProject();
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Goto)
            {
                SetFlowProject();
            }
        }

        private void UserControl_Loaded(object sender, RoutedEventArgs e)
        {
            SetModulePath();
            this.DataContext = this;
            if (SignReprotID > 0)
            {
                SetReportHistoryData();
            }
            else
            {
                CreateData();
            }
        }

        private void ReportQuery_Completed(object sender, EventArgs e)
        {
            LoadOperation<Proj_SignReport> result = (LoadOperation<Proj_SignReport>)sender;
            if (result.IsComplete)
            {
                if (result.TotalEntityCount >= 1)
                {
                    _reportInfoList.Clear();
                    foreach (Proj_SignReport report in result.Entities)
                    {
                        _reportInfoList.Add(report);
                        if (report.CreateUserID == WebContext.Current.User.UserID)
                        {
                            isModifyCreate = true;
                        }
                        HistoryDataForm.CurrentItem = report;
                    }
                }
                ReportCollectionView = new PagedCollectionView(_reportInfoList);
                if (ReportCollectionView.Count == 0)
                {
                    HistoryToolbar.DeleteButton.IsEnabled = false;
                }
                HistoryToolbar.SaveButton.IsEnabled = false;
                this.DataContext = ReportCollectionView;
                //设置权限
                //SetToolbarPermission();
                //设置当前用户权限
                SetCurrentUserControl();
            }
            else if (result.HasError)
            {
                ErrorWindow.CreateNew(result.Error.InnerException);
            }
        }

        private void ReportDataGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (HistoryDataForm.CurrentItem != null)
            {
                if ((HistoryDataForm.CurrentItem as Proj_SignReport).SignReportID != 0)
                    ReportFileBox.Directory = System.IO.Path.Combine(this._modulePath, (HistoryDataForm.CurrentItem as Proj_SignReport).SignReportID.ToString());
            }
 
        }

        private void FlowWin_Unloaded(object sender, RoutedEventArgs e)
        {
            if ((sender as FlowWindow).IsSuccessStart)
            {
                RefreshData();
            }
            else if ((sender as FlowWindow).IsSuccessGoto)
            {
                RefreshData();
            }
            else if ((sender as FlowWindow).IsSuccessBack)
            {
                RefreshData();
            }
        }
        #endregion

        private void ChangeTabControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (sender == null) return;
            if ((sender as TabControl).SelectedItem == BasicInfoTabItem)
            {
            }
            else if ((sender as TabControl).SelectedItem == FlowTabItem)
            {
                if (ParentPage.ReportInfoControl.ReportCollectionView.CurrentItem != null)
                {
                    if (HistoryDataForm.CurrentItem != null)
                    {
                        FlowDetailInfo.InitializeData((HistoryDataForm.CurrentItem as Proj_SignReport).TransationGUID);
                    }
                }
            }
        }

        private void FlowDetailInfo_Loaded(object sender, RoutedEventArgs e)
        {
            if (ParentPage.ReportInfoControl.ReportCollectionView.CurrentItem != null)
            {
                if (HistoryDataForm.CurrentItem != null)
                {
                    FlowDetailInfo.InitializeData((HistoryDataForm.CurrentItem as Proj_SignReport).TransationGUID);
                }
            }
        }
    }
}
