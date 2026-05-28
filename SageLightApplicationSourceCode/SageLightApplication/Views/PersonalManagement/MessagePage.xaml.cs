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
using SageLightApplication.Web.Services;
using System.Collections.ObjectModel;
using SageLightApplication.Web.Models;
using System.Windows.Data;
using System.ServiceModel.DomainServices.Client;
using SageLightApplication.Assets.Resources;
using SageLightApplication.Lib.Definitions;
using SageLightApplication.Views.FinanceManagement;
using SageLightApplication.Controls;
using SageLightApplication.Views.ProjectManagement;
using SageLightApplication.Models;

namespace SageLightApplication.Views.PersonalManagement
{
    public partial class MessagePage : Page
    {
        #region 属性
        private string _moduleID = string.Empty;
        private string _modulePath = string.Empty;
        private bool _allowOpen = false;
        private string userID = WebContext.Current.User.UserID.ToString();
        private SystemDomainContext _sdc = new SystemDomainContext();
        //我的消息
        public ObservableCollection<spGetInformationByToUserID_Result> _informationList =
            new ObservableCollection<spGetInformationByToUserID_Result>();
        private PagedCollectionView _informationView;
        /// <summary>
        /// 我的消息信息
        /// </summary>
        public PagedCollectionView InformationiView
        {
            get
            {
                if (_informationView == null)
                {
                    this._informationView = new PagedCollectionView(this._informationList);
                    this._informationView.PageSize = 20;
                }
                return _informationView;
            }
        }
        #endregion
        public MessagePage()
        {
            InitializeComponent();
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

        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            SetButtonStatus();
            GetInformationDetail();
            this.RealCollectionDataPager.Source = InformationiView;
        }

        private void SetButtonStatus()
        {
            this.myToolbar.CollapsedAllButton();
            this.myToolbar.DeleteButton.Visibility = Visibility.Visible;
            this.myToolbar.DeleteButton.IsEnabled = true;
        }

        private void GetInformationDetail()
        {
            var lo = this._sdc.Load(this._sdc.spGetInformationDetailByToUserID_ProcedureQuery(Convert.ToInt32(userID),-1,-1));
            lo.Completed += (s, eve) =>
            {
                _informationList.Clear();
                IEnumerator<spGetInformationByToUserID_Result> ie = lo.Entities.GetEnumerator();
                if (lo.Entities.Count() > 0)
                {
                    while (ie.MoveNext())
                    {
                        _informationList.Add(ie.Current);
                    }
                    this.InformationListDataGrid.ItemsSource = InformationiView;
                }
                myBusyIndicator.IsBusy = false;
            };
        }

        private void InformationHyperLink_Click(object sender, RoutedEventArgs e)
        {
            int detailID = int.Parse((sender as HyperlinkButton).Tag.ToString());
            var lo = this._sdc.Load(this._sdc.spGetInformationDetailByToUserID_ProcedureQuery(WebContext.Current.User.UserID, detailID, -1));
            lo.Completed += (s, eve) =>
            {
                if (lo.IsComplete && lo.TotalEntityCount > 0)
                {
                    spGetInformationByToUserID_Result result = lo.Entities.FirstOrDefault();
                    if (result != null)
                    {
                        if (!string.IsNullOrEmpty(result.Uri))
                        {
                            if (result.Uri.IndexOf("MessageInfoPage.xaml") > 0)
                            {
                                string strUri = string.Format(result.Uri + "&DetailID=" + detailID);
                                //string strUri = string.Format("/Views/PersonalManagement/MessageInfoPage.xaml" + "?ID={0}&Name={1}&Path={2}&Open={3}&DetailID={4}", _moduleID, Title, _modulePath, _allowOpen, (sender as HyperlinkButton).Tag.ToString());
                                this.NavigationService.Navigate(new Uri((strUri), UriKind.Relative));
                            }
                            else if ((result.Uri.IndexOf("ProjectInfoPage.xaml") > 0) || (result.Uri.IndexOf("ReportHistoryWindow.xaml") > 0))
                            {
                                string[] paramStr = result.Uri.Split('&');
                                string module = DataConfigModel.Instance.ModuleIDByPage["ProjectInfoPage"];//paramStr[0].Remove(0, 49);
                                string name = paramStr[1].Remove(0, 5);
                                string path = paramStr[2].Remove(0, 5);
                                string allowOpen = paramStr[3].Remove(0, 5);
                                string projectid = paramStr[4].Remove(0, 10);
                                ProjectInfoWindow piw = new ProjectInfoWindow(module, name, path, false, int.Parse(projectid), 0, 0, 0, 0);
                                piw.Show();
                            }
                            else if (result.Uri.IndexOf("InvoiceInfoPage.xaml") > 0)
                            {
                                string[] paramStr = result.Uri.Split('&');
                                string module = paramStr[0].Remove(0, 49);
                                string name = paramStr[1].Remove(0, 5);
                                string path = paramStr[2].Remove(0, 5);
                                string allowOpen = paramStr[3].Remove(0, 5);
                                string invoiceid = paramStr[4].Remove(0, 10);
                                string contractid = paramStr[5].Remove(0, 11);
                                InvoiceInfoWindow iiw = new InvoiceInfoWindow(module, name, path, false, int.Parse(invoiceid), int.Parse(contractid));
                                iiw.Show();
                            }
                            else if (result.Uri.IndexOf("MessageBoard.xaml") >= 0)
                            {
                                string[] paramStr = result.Uri.Split('&');
                                string module = paramStr[0].Remove(0, 21);
                                string number = paramStr[1].Remove(0, 5);
                                string allowOpen = paramStr[2].Remove(0, 5);
                                string projectID = paramStr[3].Remove(0, 10);
                                string name = string.Empty;
                                if (paramStr[4] != null)
                                {
                                    name = paramStr[4].Remove(0, 12);
                                }
                                MessageBoard window = new MessageBoard();
                                window.Title = name;
                                window.ProjectNumber = number;
                                window.ModuleID = int.Parse(module);
                                window.ModuleItemID = int.Parse(projectID);
                                window.ProjectName = name;
                                window.Show();
                            }
                        }
                    }
                }
            };
        }

        //Toolbar 点击事件
        private void InformationToolbar_ToolbarAction(object sender, Lib.Helper.ToolbarEventArgs e)
        {
            if (e.ToolbarAction == Constants.ToolbarAction.Delete)
            {
                if ((this.InformationListDataGrid.SelectedItem as spGetInformationByToUserID_Result) != null)
                {
                    spGetInformationByToUserID_Result selectItem = InformationListDataGrid.SelectedItem as spGetInformationByToUserID_Result;
                    MessageBoxResult result = MessageBox.Show(string.Format(PageStrings.SystemInformation_DeleteingItem, selectItem.Title), OtherStrings.MessageBox_Title, MessageBoxButton.OKCancel);
                    if (result == MessageBoxResult.OK)
                    {
                        //删除当前用户对这条消息的项
                        InformationiView.Remove(selectItem);
                        _sdc.spSys_InformationDetailHandleProcedure(0, selectItem.DetailID, "REMOVE");
                    }
                }
                else
                {
                    MessageBox.Show(string.Format(PageStrings.MessagePage_DeleteingWaring), OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                }
            }
        }
    }
}
