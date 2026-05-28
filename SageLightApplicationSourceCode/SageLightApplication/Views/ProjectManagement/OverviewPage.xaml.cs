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
using SageLightApplication.Lib.Definitions;
using SageLightApplication.Models;
using SageLightApplication.Windows;


namespace SageLightApplication.Views.ProjectManagement
{
    public partial class OverviewPage : Page
    {
        private string _moduleID = string.Empty;
        private string _modulePath = string.Empty;
        private bool _allowOpen = false;      
        public OverviewPage()
        {
            InitializeComponent();
           this.ServerInfoControl.Infotype = Constants.ServerType.Project;
           this.ServerInfoControl.RowInfo = "Ten";
           ServerInfoControl.ParentPage = (Page)this;
           this.CompleteProjectInfoControl.Infotype= Constants.ServerType.CompleteProject;
           this.CompleteProjectInfoControl.RowInfo = "Ten";
           CompleteProjectInfoControl.ParentPage = (Page)this;
           this.JoingProjectInfoControl.Infotype = Constants.ServerType.PayableInfo;
           this.JoingProjectInfoControl.RowInfo = "Ten";
           JoingProjectInfoControl.ParentPage = (Page)this;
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
            }
        }

        private void MoreProject_Click(object sender, RoutedEventArgs e)
        {
            ServiceInfoWindow service = new ServiceInfoWindow();
            service.Title = "待办项目信息";
            service.MyServiceInfoWindow.Infotype = Constants.ServerType.Project;
            service.MyServiceInfoWindow.RowInfo = "all";
            service.Show();
            service.MyServiceInfoWindow.ParentPage = (Page)this;
        }
        private void MoreCompleteProject_Click(object sender, RoutedEventArgs e)
        {
            ServiceInfoWindow services = new ServiceInfoWindow();
            services.Title = "完成项目信息";
            services.MyServiceInfoWindow.Infotype = Constants.ServerType.CompleteProject;
            services.MyServiceInfoWindow.RowInfo = "all";
            services.Show();
            services.MyServiceInfoWindow.ParentPage = (Page)this;
        }

        private void MoreMoreJoingProject_Click(object sender, RoutedEventArgs e)
        {
            ServiceInfoWindow services = new ServiceInfoWindow();
            services.Title = "参与项目信息";
            services.MyServiceInfoWindow.Infotype = Constants.ServerType.PayableInfo;
            services.MyServiceInfoWindow.RowInfo = "all";
            services.Show();
            services.MyServiceInfoWindow.ParentPage = (Page)this;
        }
    }
}
