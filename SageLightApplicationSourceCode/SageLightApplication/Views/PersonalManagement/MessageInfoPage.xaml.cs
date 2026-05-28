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
using System.ServiceModel.DomainServices.Client;
using SageLightApplication.Web.Models;
using SageLightApplication.Web.Services;
using SageLightApplication.Models;
using SageLightApplication.Lib.Definitions;
using SageLightApplication.Assets.Resources;

namespace SageLightApplication.Views.PersonalManagement
{
    public partial class MessageInfoPage : Page
    {
        #region 属性
        private string _moduleID = string.Empty;
        private string _modulePath = string.Empty;
        private bool _allowOpen = false;
        private int _informationDetailID;
        private SystemDomainContext _sdc = new SystemDomainContext();
        private string userID = WebContext.Current.User.UserID.ToString();
        #endregion
        public MessageInfoPage()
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

                if (this.NavigationContext.QueryString.ContainsKey("DetailID"))
                {
                    int.TryParse(this.NavigationContext.QueryString["DetailID"], out _informationDetailID);
                }
            }
        }

        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            SetButtonStatus();
            SetInformation();
        }

        private void SetButtonStatus() 
        {
            this.InformationToolbar.CollapsedAllButton();
            this.InformationToolbar.DeleteButton.Visibility = Visibility.Visible;
            this.InformationToolbar.DeleteButton.IsEnabled = true;
            this.InformationToolbar.BackButton.Visibility = Visibility.Visible;
            this.InformationToolbar.BackButton.IsEnabled = true;
        }

        private void SetInformation()
        {
            var moduleQuery = _sdc.Load(this._sdc.spGetInformationDetailByToUserID_ProcedureQuery(Convert.ToInt32(userID), _informationDetailID, -1));

            moduleQuery.Completed += (s, ev) =>
            {
                if (moduleQuery.Entities.Count() > 0)
                {
                    if (moduleQuery.Entities.SingleOrDefault() != null)
                    {
                        InfomationDataForm.CurrentItem =moduleQuery.Entities.FirstOrDefault();
                    }
                }
            };
        }

        private void SetInitData()
        {
            //机构列表
            ComboBox institutionComBox = (ComboBox)InfomationDataForm.FindNameInContent("InstitutionComBox");
            institutionComBox.ItemsSource = CommonDataModel.Instance.Institution;
        }

        private void InfomationDataForm_ContentLoaded(object sender, DataFormContentLoadEventArgs e)
        {
            SetInitData();
        }

        //Toolbar 点击事件
        private void InformationToolbar_ToolbarAction(object sender, Lib.Helper.ToolbarEventArgs e)
        {
            if (InfomationDataForm.CurrentItem != null)
            {
                if (e.ToolbarAction == Constants.ToolbarAction.Delete)
                {
                    if ((this.InfomationDataForm.CurrentItem as spGetInformationByToUserID_Result) != null)
                    {
                        if (Convert.ToString((this.InfomationDataForm.CurrentItem as spGetInformationByToUserID_Result).CreateUserID) == userID)
                        {
                            spGetInformationByToUserID_Result selectItem = InfomationDataForm.CurrentItem as spGetInformationByToUserID_Result;
                            MessageBoxResult result = MessageBox.Show(string.Format(PageStrings.SystemInformation_DeleteingItem, selectItem.Title), OtherStrings.MessageBox_Title, MessageBoxButton.OKCancel);
                            if (result == MessageBoxResult.OK)
                            {
                                //删除当前用户对这条消息的项
                                _sdc.spSys_InformationDetailHandleProcedure(0, selectItem.DetailID, "REMOVE");
                                string strUri = string.Format("/Views/PersonalManagement/MessagePage.xaml" + "?ID={0}&Name={1}&Path={2}&Open={3}", _moduleID, Title, _modulePath, _allowOpen);
                                this.NavigationService.Navigate(new Uri((strUri), UriKind.Relative));
                            }
                        }
                        else 
                        {
                            MessageBox.Show(string.Format(PageStrings.MessagePage_DeleteingWaring,OtherStrings.MessageBox_Title,MessageBoxButton.OK));
                        }
                    }
                }
                else if (e.ToolbarAction == Constants.ToolbarAction.Back)
                {
                    this.NavigationService.GoBack();
                }
            }
        }
    }
}
