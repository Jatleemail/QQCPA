using System;
using System.Windows.Controls;
using System.Windows.Navigation;

namespace SageLightApplication.Views.CustomerManagement
{
    public partial class ServiceUnitListPage : Page
    {
        private string _moduleID = string.Empty;
        private string _modulePath = string.Empty;
        private bool _allowOpen = false;

        #region 初始化页面
        public ServiceUnitListPage()
        {
            InitializeComponent();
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

                string strUri = string.Format("/Views/CustomerManagement/CustomerListPage.xaml" + "?ID={0}&Name={1}&Path={2}&Open={3}&IsService=true", _moduleID, Title, _modulePath, _allowOpen);
                this.NavigationService.Navigate(new Uri((strUri), UriKind.Relative));
            }
        }
        #endregion

    }
}
