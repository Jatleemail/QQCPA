using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Data;
using SageLightApplication.Web.Models;
using SageLightApplication.Web.Services;
using System.ServiceModel.DomainServices.Client;
using System.Collections.ObjectModel;
using SageLightApplication.Models;
using SageLightApplication.Assets.Resources;
using SageLightApplication.Helpers;
using SageLightApplication.Controls;
using SageLightApplication.Lib.Helper;
using SageLightApplication.Windows;

namespace SageLightApplication.Views.ProjectManagement
{
    public partial class ReportHistoryListWindow : ChildWindow
    {
        #region 属性设置
        private FlowDomainContext _flowContext = new FlowDomainContext();
        private ProjectDomainContext _projContext = new ProjectDomainContext();
        public ProjectInfoWindow ParentPage { get; set; }
        private ProjectDomainContext _projectContext = new ProjectDomainContext();
        public PagedCollectionView ReportCollectionView { get; set; }
        public ObservableCollection<Proj_SignReport> _reportInfoList =
            new ObservableCollection<Proj_SignReport>();

        private string _projectNumber;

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

        #endregion

        public ReportHistoryListWindow(ProjectInfoWindow parentPage, int reportID)
        {
            InitializeComponent();
            _reportTempID = reportID;
            ParentPage = parentPage;
            HistoryToolbar.ToolbarAction += new Controls.Toolbar.ToolbarClick(HistoryToolbar_ToolbarAction);
            SetReportHistoryData();
        }

        //Toolbar菜单选择处理
        private void HistoryToolbar_ToolbarAction(object sender, ToolbarEventArgs e)
        {
            if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Create)
            {
                //CreateData();
                Proj_SignReport signReport = new Proj_SignReport();
                signReport.ReportID = _reportTempID;
                ReportHistoryWindow HistoryWin = new ReportHistoryWindow(ParentPage, signReport);
                HistoryWin.Unloaded += new RoutedEventHandler(HistoryWin_Unloaded);
                HistoryWin.Show();
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Delete)
            {
                //DeleteData();
                if (HistoryDataGrid.SelectedItem != null)
                {
                _flowContext.Load(_flowContext.GetFlow_DealTransationQuery().Where(
                    c=>c.TransationGUID == (HistoryDataGrid.SelectedItem as Proj_SignReport).TransationGUID),
                    s => 
                        {
                            if (s.Entities.Count() > 0)
                            {
                                MessageBox.Show(PageStrings.ReportFlow_CannotDelete);
                            }
                            else 
                            {
                                DeleteData();
                            }
                        },null);
                }
            }
        }

        public bool DeleteData()
        {
            bool isDeleted = false;
            if ((HistoryDataGrid.SelectedItem as Proj_SignReport).SignReportID != 0)
            {
                ParentPage.ProjectBusyIndicator.IsBusy = true;
                _projectContext.Proj_SignReports.Remove(HistoryDataGrid.SelectedItem as Proj_SignReport);
                _projectContext.SubmitChanges(c =>
                {
                    if (c.IsComplete)
                    {
                        ParentPage.ProjectBusyIndicator.IsBusy = false;
                        isDeleted = true;
                        MessageBox.Show(PageStrings.Reportpage_DeleteSuccess, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                        ReportCollectionView.Remove(HistoryDataGrid.SelectedItem as Proj_SignReport);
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

        private string _moduleSubID = "003";
        private void SetToolbarPermission()
        {
            HistoryToolbar.CollapsedAllButton();
            if (WebContext.Current.User.isSupperUser)
            {
                //超级角色
                HistoryToolbar.CreateButton.Visibility = System.Windows.Visibility.Visible;
                //HistoryToolbar.SaveButton.Visibility = System.Windows.Visibility.Visible;
                HistoryToolbar.DeleteButton.Visibility = System.Windows.Visibility.Visible;
            }
            else
            {
                //普通角色
                bool[] _userPermissions = GetUserPermission.GetModulePermission(ParentPage.ModuleID + _moduleSubID);
                if (_userPermissions[1])
                {
                    //有新增权限
                    HistoryToolbar.CreateButton.Visibility = System.Windows.Visibility.Visible;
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

        }

        public void SetReportHistoryData()
        {
            var query = this._projectContext.Load(this._projectContext.GetSignReportByReportIDQuery(_reportTempID));
            query.Completed += new System.EventHandler(ReportHistoryQuery_Completed);
        }

        private void ReportHistoryQuery_Completed(object sender, EventArgs e)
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
                SetToolbarPermission();
                //设置当前用户权限
                //SetCurrentUserControl();
            }
            else if (result.HasError)
            {
                ErrorWindow.CreateNew(result.Error.InnerException);
            }
        }

        private void ReportChangeHyperLink_Click(object sender, RoutedEventArgs e)
        {
            ReportHistoryWindow HistoryWin = new ReportHistoryWindow(ParentPage,
                ReportCollectionView.CurrentItem as Proj_SignReport);
            HistoryWin.Unloaded += new RoutedEventHandler(HistoryWin_Unloaded);
            HistoryWin.Show();
        }

        private void HistoryWin_Unloaded(object sender, RoutedEventArgs e)
        {
            SetReportHistoryData();
        }

    }
}

