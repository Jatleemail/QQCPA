using System.Windows.Controls;
using System.Windows.Navigation;
using System.Windows.Data;
using SageLightApplication.Web.Services;
using System.ServiceModel.DomainServices.Client;
using SageLightApplication.Web.Models;
using System.Collections.ObjectModel;
using System;
using System.Collections.Generic;
using SageLightApplication.Models;

namespace SageLightApplication.Views.SystemManagement
{
    public partial class OverviewPage : Page
    {
        private string _moduleID;
        private string _modulePath;
        private bool _allowOpen = false;

        private SystemDomainContext _sdc = new SystemDomainContext();
  
        public OverviewPage()
        {
            InitializeComponent();
            this.DataContext = this;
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

        private void Page_Loaded(object sender, System.Windows.RoutedEventArgs e)
        {
            
        }       
    }
}
