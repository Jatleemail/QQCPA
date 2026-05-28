using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.ServiceModel.DomainServices.Client;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Navigation;
using SageLightApplication.Assets.Resources;
using SageLightApplication.Controls;
using SageLightApplication.Lib.Definitions;
using SageLightApplication.Lib.Helper;
using SageLightApplication.Models;
using SageLightApplication.Web.Models;
using SageLightApplication.Web.Services;
using SageLightApplication.Windows;
using SageLightApplication.Helpers;
using System.Windows.Input;

namespace SageLightApplication.Views.FinanceManagement
{
    public partial class FinanceSummaryPage : Page
    {

        #region 属性定义
        private SearchFilter sf = new SearchFilter();
        private string _moduleID = string.Empty;
        private string _modulePath = string.Empty;
        private bool _allowOpen = false;
        #endregion

        public FinanceSummaryPage()
        {
            InitializeComponent();
            this.DataContext = this;
            //_isSupperUser = WebContext.Current.User.isSupperUser;
            //_isBalanceUser = WebContext.Current.User.isBalanceUser;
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
                {
                    this._moduleID = this.NavigationContext.QueryString["ID"];
                    contractSumCtl.ModuleID = _moduleID;
                    projectSumCtl.ModuleID = _moduleID;
                }
                if (this.NavigationContext.QueryString.ContainsKey("Name"))
                {
                    this.Title = this.NavigationContext.QueryString["Name"];
                    contractSumCtl.ModulePath = _modulePath;
                    projectSumCtl.ModulePath = _modulePath;
                }
                if (this.NavigationContext.QueryString.ContainsKey("Path"))
                    this._modulePath = this.NavigationContext.QueryString["Path"];

                if (this.NavigationContext.QueryString.ContainsKey("Open"))
                {
                    this._allowOpen = this.NavigationContext.QueryString["Open"].ToLower() == "true" ? true : false;
                    contractSumCtl.AllowOpen = _allowOpen;
                    projectSumCtl.AllowOpen = _allowOpen;
                }
            }
        }

        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            bool isSupperRole = false;
            if (DataConfigModel.Instance.SupperRole.ContainsKey(WebContext.Current.User.Name))
            {
                isSupperRole = true;
            }
            bool[] _userPermissions = GetUserPermission.GetModulePermission("004001001");
            if (_userPermissions.Length>0)
            {
                if (_userPermissions[0] || isSupperRole)
                {
                    projectItem.Visibility = System.Windows.Visibility.Visible;
                }
                else
                {
                    projectItem.Visibility = System.Windows.Visibility.Collapsed;
                }
            }
            else
            {
                projectItem.Visibility = System.Windows.Visibility.Collapsed;
            }
        }
    }
}
