using System;
using System.Linq;
using System.Windows;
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
using System.Windows.Controls;

namespace SageLightApplication.Views.ProjectManagement
{
    public partial class ServiceProjectControl : UserControl,IProjectControl
    {
        #region 属性
        public ProjectInfoWindow ParentPage { get; set; }
        private ProjectDomainContext _projectContext = new ProjectDomainContext();
        public PagedCollectionView ProjectCollectionView { get; set; }
        public ObservableCollection<spGetProjectListByCondition_Result> ProjectInfoList =
            new ObservableCollection<spGetProjectListByCondition_Result>();
        private string _projectNumber;
        private string _modulePath;

        private int _contractID;
        public int ContractID
        {
            get { return _contractID; }
            set { _contractID = value; }
        }

        private byte _institutionID;
        public byte InstitutionID
        {
            get { return _institutionID; }
            set { _institutionID = value; }
        }

        private string _customerIDs;
        public string CustomerIDs
        {
            get { return _customerIDs; }
            set { _customerIDs = value; }
        }

        public string ProjectNumber
        {
            get { return _projectNumber; }
            set { _projectNumber = value; }
        }
        #endregion

        public ServiceProjectControl()
        {
            InitializeComponent();
        }

        #region 实现接口IProjectControl
        private string _moduleSubID = "006";
        public string ModuleSubID
        {
            get { return _moduleSubID; }
        }

       

        public void CreateData()
        {

        }

        public void ModifyData()
        {

        }

        public void SaveData()
        {
            throw new NotImplementedException();
        }

        public bool DeleteData()
        {
            throw new NotImplementedException();
        }

        public void RefreshData()
        {
            //var queray = _projectContext.Load(this._projectContext.GetProjectInfoByIDQuery(ParentPage.ProjectID));
            //queray.Completed += new EventHandler(FirstQuery_Completed);
            var query = this._projectContext.GetRelativeProjectsByCondition(
                    WebContext.Current.User.UserID, true, ParentPage.ProjectID);
            query.Completed += new EventHandler(FirstQuery_Completed);
            ParentPage.ProjectBusyIndicator.IsBusy = true;
        }

        public void Release()
        {
            throw new NotImplementedException();
        }

        public void StartProject()
        {
            throw new NotImplementedException();
        }

        public void SetFlowProject()
        {
            throw new NotImplementedException();
        }


        public void CancelEdit()
        {
            throw new NotImplementedException();
        }
        //显示指定项目的详细信息
        
        #endregion

        public void FirstQuery_Completed(object sender, EventArgs e)
        {
            try
            {
                ParentPage.ProjectBusyIndicator.IsBusy = false;
                InvokeOperation<List<spGetProjectListByCondition_Result>> result = (InvokeOperation<List<spGetProjectListByCondition_Result>>)sender;
                if (result.HasError)
                {
                    ErrorWindow.CreateNew(result.Error.InnerException);
                }
                else if (result.IsComplete)
                {
                    List<spGetProjectListByCondition_Result> tempcos = result.Value;
                    ProjectInfoList.Clear();
                    foreach (spGetProjectListByCondition_Result tempco in tempcos)
                    {
                        ProjectInfoList.Add(tempco);
                    }
                    ProjectGrid.ItemsSource = ProjectInfoList;
                }
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.InnerException);
            }
        }

        private void ReportDataGrid_Loaded(object sender, RoutedEventArgs e)
        {
            
        }

        private void UserControl_Loaded(object sender, RoutedEventArgs e)
        {
            RefreshData();
            
        }

        private void SetDataBaseInfo() 
        {
        }

        
        string IProjectControl.ModuleSubID
        {
            get { throw new NotImplementedException(); }
        }

        int IProjectControl.ProjectID
        {
            get
            {
                throw new NotImplementedException();
            }
            set
            {
                throw new NotImplementedException();
            }
        }

        //显示指定项目的详细信息
        private void ProjectHyperLink_Click(object sender, RoutedEventArgs e)
        {
            //string strUri = string.Format("/Views/ProjectManagement/ProjectInfoPage.xaml" + "?ID={0}&Name={1}&Path={2}&Open={3}&ProjectID={4}&ForumID={5}", _moduleID, Title, _modulePath, _allowOpen, (sender as HyperlinkButton).Tag.ToString(), (ProjectGrid.SelectedItem as spGetProjectListByCondition_Result).BBSFormID);
            //this.NavigationService.Navigate(new Uri((strUri), UriKind.Relative));
            ProjectInfoWindow piw = new ProjectInfoWindow(ParentPage.ModuleID, ParentPage.Title.ToString(), _modulePath, false, (int)((sender as HyperlinkButton).Tag), 0,0,0,0);
            piw.Show();
        }

        private void ProjectGrid_LoadingRow(object sender, DataGridRowEventArgs e)
        {
            StackPanel bbsCtlPanel = (StackPanel)this.ProjectGrid.Columns[3].GetCellContent(e.Row).FindName("ProBBS");
            if (bbsCtlPanel != null)
            {
                bbsCtlPanel.Children.Clear();
                spGetProjectListByCondition_Result rowItem = e.Row.DataContext as spGetProjectListByCondition_Result;
                BBSCtl bbsCtl = new BBSCtl();
                bbsCtl.ModuleID = int.Parse(ParentPage.ModuleID);
                if (rowItem != null)
                {
                    bbsCtl.ModuleItemID = rowItem.ProjectID;
                }
                bbsCtl.ThemeTitle = rowItem.Number;
                bbsCtlPanel.Children.Add(bbsCtl);
            }
        }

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
                        ObservableCollection<Proj_ReportInfo> reportList = new ObservableCollection<Proj_ReportInfo>();
                        while (ie.MoveNext())
                        {
                                reportList.Add(ie.Current);
                        }
                        (((e.DetailsElement as TabControl).Items[0] as TabItem).Content as DataGrid).ItemsSource  = reportList;
                    }
                 };
                //加载流程数据
                 (((e.DetailsElement as TabControl).Items[1] as TabItem).Content as ProjectFlowControl).TransationGUID =
                    ((e.DetailsElement as TabControl).DataContext as spGetProjectListByCondition_Result).TransationGUID;
            }
        }
    }
}
