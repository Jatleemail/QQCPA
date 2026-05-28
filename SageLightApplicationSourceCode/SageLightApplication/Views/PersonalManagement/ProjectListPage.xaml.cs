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
using System.Windows.Navigation;
using System.Collections.ObjectModel;
using SageLightApplication.Web.Services;
using SageLightApplication.Web.Models;
using SageLightApplication.Models;
using SageLightApplication.Lib.Definitions;
using SageLightApplication.Lib.Helper;
using System.ServiceModel.DomainServices.Client;
using System.Windows.Data;
using SageLightApplication.Controls;
using System.Collections;
using SageLightApplication.Views.ProjectManagement;

namespace SageLightApplication.Views.PersonalManagement
{
    public partial class ProjectListPage : Page
    {
        #region  属性
        private string _moduleID = string.Empty;
        private string _modulePath = string.Empty;
        private bool _allowOpen = false;
        private ProjectDomainContext _projectContext = new ProjectDomainContext();
        private ObservableCollection<spGetProjectBaseInfo_Result> _projectCollection = new ObservableCollection<spGetProjectBaseInfo_Result>();

        private int projectID;

        public int ProjectID
        {
            get { return projectID; }
            set { projectID = value; }
        }

        private string projectNumber;

        public string ProjectNumber
        {
            get { return projectNumber; }
            set { projectNumber = value; }
        }
        private PagedCollectionView _projectCollectionView;

        public PagedCollectionView ProjectCollectionView
        {
            get
            {
                if (_projectCollectionView == null)
                {
                    this._projectCollectionView = new PagedCollectionView(this._projectCollection);
                    this._projectCollectionView.PageSize = 20;
                }
                return _projectCollectionView;
            }
        }
        #endregion

        public ProjectListPage()
        {
            InitializeComponent();
            this.DataContext = this;
        }

        // Executes when the user navigates to this page.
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
            }
        }

        private void ProjectSearchToolbar_ToolbarAction(object sender, ToolbarEventArgs e)
        {
            if (e.ToolbarAction == Constants.ToolbarAction.Search)
            {
                SearchProject();
            }
        }

        public void SearchProject() 
        {
            int content = ContentTypeComboBox.SelectedItem == null ? (int)0 : int.Parse(ContentTypeComboBox.SelectedValue.ToString());
            byte status = StatusComboBox.SelectedItem == null ? (byte)0 : byte.Parse(StatusComboBox.SelectedValue.ToString());
            string annual = YearsComboBox.SelectedItem == null ? string.Empty : YearsComboBox.SelectedValue.ToString();
            string name = ProjectSearchToolbar.SearchText.Text.Trim();
            int createUserID = WebContext.Current.User.UserID;
            var load = this._projectContext.Load(this._projectContext.GetProj_BaseInfoByIDQuery(status, name, annual, createUserID, WebContext.Current.User.UserID, content));
            load.Completed += new EventHandler(ProListQuery_Completed);   
        }

        

        private void ProListQuery_Completed(object sender, EventArgs e)
        {
            try
            {
                LoadOperation<spGetProjectBaseInfo_Result> result = (LoadOperation<spGetProjectBaseInfo_Result>)sender;
                this._projectCollection.Clear();
                if (result.TotalEntityCount >= 1)
                {
                    _projectCollection.Clear();
                    IEnumerator<spGetProjectBaseInfo_Result> ie = result.Entities.GetEnumerator();
                    while (ie.MoveNext())
                    {
                        this._projectCollection.Add(ie.Current);
                    }
                    
                    this.ProjectCollectionView.Refresh();
                }
                else 
                {
                    this._projectCollection.Clear();
                }
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.Message);
            }
            myBusyIndicator.IsBusy = false;
        }

        private void SetProjectBaseInfo() 
        {
            
        }

        

        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            //基本信息绑定            
            ContentTypeComboBox.ItemsSource = DictionaryModel.Instance.ServiceSystemLevel2;
            StatusComboBox.ItemsSource = DictionaryModel.Instance.ProjectStatus;
            YearsComboBox.ItemsSource = CommonDataModel.Instance.Annual;
            SearchProject();

            SetButtonStatus();
            
        }

        //初始化按钮状态
        private void SetButtonStatus()
        {
            this.ProjectToolbar.CollapsedAllButton();
            this.ProjectToolbar.RefreshButton.Visibility = Visibility.Visible;
            this.ProjectToolbar.BackButton.Visibility = Visibility.Visible;
            this.ProjectToolbar.BackButton.IsEnabled = true;
            this.ProjectToolbar.RefreshButton.IsEnabled = true;   
        }

        private void ProjectToolbar_ToolbarAction(object sender, ToolbarEventArgs e)
        {
            if (e.ToolbarAction == Constants.ToolbarAction.Refresh)
            {
                SearchProject();
            }
            if (e.ToolbarAction == Constants.ToolbarAction.Back)
            {
                if (this.NavigationService.CanGoBack)
                {
                    this.NavigationService.GoBack();
                }
            }    
        }

        private void ProjectHyperLink_Click(object sender, RoutedEventArgs e)
        {
            string pmid = DataConfigModel.Instance.ModuleIDByPage["ProjectInfoPage"];
            if (SystemMenu.AllSystemModule.Any(c => c.ModuleID.Equals(pmid)))
            {
                Sys_Module tempsm = SystemMenu.AllSystemModule.First(c => c.ModuleID.Equals(pmid));
                //string strUri = string.Format("/Views/ProjectManagement/ProjectInfoPage.xaml" + "?ID={0}&Name={1}&Path={2}&Open={3}&ProjectID={4}", tempsm.ModuleID, tempsm.ModuleName, tempsm.FilePath, tempsm.isRemoteOpen, (sender as HyperlinkButton).Tag.ToString());
                //this.NavigationService.Navigate(new Uri((strUri), UriKind.Relative));

                ProjectInfoWindow piw = new ProjectInfoWindow(tempsm.ModuleID, tempsm.ModuleName, tempsm.FilePath, tempsm.isRemoteOpen.GetValueOrDefault(), int.Parse((sender as HyperlinkButton).Tag.ToString()), 0,0,0,0);
                piw.Show();
            }
        }

    }
}
