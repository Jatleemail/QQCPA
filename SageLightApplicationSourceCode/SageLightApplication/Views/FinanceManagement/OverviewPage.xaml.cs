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
using SageLightApplication.Models;
using SageLightApplication.Lib.Definitions;
using SageLightApplication.Windows;
using SageLightApplication.Web.Services;
using SageLightApplication.Helpers;
using SageLightApplication.Web.Models;
using System.ServiceModel.DomainServices.Client;
using System.Collections.ObjectModel;
using SageLightApplication.Assets.Resources;
namespace SageLightApplication.Views.FinanceManagement
{
    public partial class OverviewPage : Page
    {
        #region 属性
        private string _moduleID = string.Empty;
        private string _modulePath = string.Empty;
        private bool _allowOpen = false;
        private string UserID = WebContext.Current.User.UserID.ToString();
        private FinanceDomainContext _fdc = new FinanceDomainContext();
        private SystemDomainContext _sdc = new SystemDomainContext();
        public ObservableCollection<spGetFlowBaseInfo_Result> _invoiceCollection =
            new ObservableCollection<spGetFlowBaseInfo_Result>();
        public ObservableCollection<spGetFina_RealCollectionByCondition_Result> _realCollection =
            new ObservableCollection<spGetFina_RealCollectionByCondition_Result>();
        public ObservableCollection<spGetFina_RealPayableByCondition_Result> _payableList =
            new ObservableCollection<spGetFina_RealPayableByCondition_Result>();
        
        //保存所有模块信息
        List<Sys_Module> _allSystemModule;
        //记录正在读取的操作有几项
        private int _inLoadingDomain = 0;
        //设置列出多少项记录
        private int _listItemCount = 10;
        #endregion
        public OverviewPage()
        {
            InitializeComponent();
            bool isRole = GetUserPermission.IsInRole(1);
            bool[] getModulePermission = GetUserPermission.GetModulePermission("004002");
            bool isModulePermission = GetUserPermission.IsModulePermission("004002", Constants.UserPermission.CanLook);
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
            }
        }

        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            myBusyIndicator.IsBusy = true;
            LoadAllModuleID();
        }

        private void LoadAllModuleID()
        {
            var querySysMenu = _sdc.Load(_sdc.GetSystemMenuQuery(WebContext.Current.User.UserRoles));
            querySysMenu.Completed += new EventHandler(QuerySysMenu_Completed);
        }

        /// <summary>
        /// 处理系统菜单的数据
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void QuerySysMenu_Completed(object sender, EventArgs e)
        {
            try
            {
                if (_inLoadingDomain == 0)
                {
                    myBusyIndicator.IsBusy = false;
                }
                LoadOperation<Sys_Module> result = (LoadOperation<Sys_Module>)sender;
                if (result.TotalEntityCount >= 1)
                {
                    _allSystemModule = new List<Sys_Module>(result.Entities);
                    LoadAllData();
                }
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.Message);
            }
        }

        private void LoadAllData()
        {
            Sys_Module menuData;
            string strUri;
            bool remoteOpen = false;

            List<short> custTypes = new List<short>();
            custTypes.Add(DataConfigModel.Instance.InvoiceType["Invoice"]);
            custTypes.Add(DataConfigModel.Instance.InvoiceType["Payable"]);
            custTypes.Add(DataConfigModel.Instance.InvoiceType["Receiveable"]);
            custTypes.Add(DataConfigModel.Instance.InvoiceType["PayableNotBalance"]);
            custTypes.Add(DataConfigModel.Instance.InvoiceType["ReceiveableNotBalance"]);
            

            //发票信息
            menuData = _allSystemModule.FirstOrDefault(c => c.ModuleID == DataConfigModel.Instance.ModuleIDByPage["InvoicePage"]);
            if (menuData != null)
            {
                if (menuData.isRemoteOpen == true)
                {
                    remoteOpen = true;
                }
                else
                {
                    remoteOpen = false;
                }
                InvoiceTabItem.Header = menuData.ModuleName;
                strUri = "/Views/" + string.Format(menuData.NavigateUri + "?ID={0}&Name={1}&Path={2}&Open={3}", menuData.ModuleID, menuData.ModuleName, menuData.FilePath, remoteOpen);
                InvoiceHyperlink.Tag = strUri;

                _inLoadingDomain++;
                var load = this._fdc.Load(this._fdc.GetInvoiceByToDuUserIDQuery(UserID));
                load.Completed += new EventHandler(load_Completed);
            }
            //收款信息
            menuData = null;
            menuData = _allSystemModule.FirstOrDefault(c => c.ModuleID == DataConfigModel.Instance.ModuleIDByPage["ReceiveablePage"]);
            if (menuData != null)
            {
                if (menuData.isRemoteOpen == true)
                {
                    remoteOpen = true;
                }
                else
                {
                    remoteOpen = false;
                }
                ReceiveableTabItem.Header = menuData.ModuleName;
                strUri = "/Views/" + string.Format(menuData.NavigateUri + "?ID={0}&Name={1}&Path={2}&Open={3}", menuData.ModuleID, menuData.ModuleName, menuData.FilePath, remoteOpen);
                ReceiveableHyperlink.Tag = strUri;

                _inLoadingDomain++;
                //var load = this._fdc.Load(this._fdc.GetContractAllNoPayingQuery());
                //load.Completed += new EventHandler(Secondload_Completed);
                _fdc.GetFina_RealCollectionByCondition(WebContext.Current.User.UserID, WebContext.Current.User.isSupperUser, false, 25, 0, null, lo =>
                {
                    if (lo.IsComplete)
                    {
                        try
                        {
                            this._realCollection.Clear();
                            foreach (spGetFina_RealCollectionByCondition_Result r in lo.Value)
                            {
                                _realCollection.Add(r);
                            }
                            ReceiveableList.ItemsSource = _realCollection;
                        }
                        catch (Exception ex)
                        {
                            ErrorWindow.CreateNew(ex.Message);
                        }
                    }
                }, null);
            }
            //未付款项
            menuData = null;
            menuData = _allSystemModule.FirstOrDefault(c => c.ModuleID == DataConfigModel.Instance.ModuleIDByPage["PayablePage"]);
            if(menuData != null)
            {
                if (menuData.isRemoteOpen == true)
                {
                    remoteOpen = true;
                }
                else 
                {
                    remoteOpen = false;
                }
                PayableTabItem.Header = menuData.ModuleName;
                strUri = "/Views/" + string.Format(menuData.NavigateUri + "?ID={0}&Name={1}&Path={2}&Open={3}", menuData.ModuleID, menuData.ModuleName, menuData.FilePath, remoteOpen);
                PayableHyperlink.Tag = strUri;

                _inLoadingDomain++;
                _fdc.GetFina_RealPayableByCondition(WebContext.Current.User.UserID, WebContext.Current.User.isSupperUser, false, 25, 0, null, lo =>
                {
                    if (lo.IsComplete)
                    {
                        try
                        {
                            this._payableList.Clear();
                            foreach (spGetFina_RealPayableByCondition_Result r in lo.Value)
                            {
                                _payableList.Add(r);
                            }
                            PayableList.ItemsSource = _payableList;
                        }
                        catch (Exception ex)
                        {
                            ErrorWindow.CreateNew(ex.Message);
                        }
                    }
                }, null);
            }

        }

        //处理基本信息
        private void load_Completed(object sender, EventArgs e)
        {
            try
            {
                _inLoadingDomain--;
                LoadOperation<spGetFlowBaseInfo_Result> result = (LoadOperation<spGetFlowBaseInfo_Result>)sender;
                this._invoiceCollection.Clear();
                if (result.TotalEntityCount >= 1)
                {
                    IEnumerator<spGetFlowBaseInfo_Result> ie = result.Entities.GetEnumerator();
                    while (ie.MoveNext())
                    {
                        this._invoiceCollection.Add(ie.Current);
                    }
                    InvoiceList.ItemsSource = _invoiceCollection;
                }
                else
                {
                    this._invoiceCollection.Clear();
                }
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.Message);
            }
        }

        private void InvoiceList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            Sys_Module menuData = _allSystemModule.FirstOrDefault(c => c.ModuleID == DataConfigModel.Instance.ModuleIDByPage["InvoicePage"]);
            bool remoteOpen = false;
            ListBox tempLB = (ListBox)sender;

            if (menuData.isRemoteOpen == true)
            {
                remoteOpen = true;
            }
            string strUri = string.Format("/Views/FinanceManagement/InvoiceListPage.xaml" + "?ID={0}&Name={1}&Path={2}&Open={3}&InvoiceID={4}", menuData.ModuleID, menuData.ModuleName, menuData.FilePath, remoteOpen, (InvoiceList.SelectedItem as spGetFlowBaseInfo_Result).InvoiceID);
            this.NavigationService.Navigate(new Uri((strUri), UriKind.Relative));
        }

        private void ReceiveableList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            ShowWindow("RealCollection", ReceiveableList.SelectedItem);
        }

        private void PayableList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            ShowWindow("RealPayable", PayableList.SelectedItem);
        }
        void ShowWindow(string type,object SelectedItem)
        {
            switch (type)
            {
                case "RealCollection":
                    spGetFina_RealCollectionByCondition_Result ritem = SelectedItem as spGetFina_RealCollectionByCondition_Result;
                    RealCollectionInfoWindow rwin = new RealCollectionInfoWindow(_moduleID, "实收信息：【" + ritem.Title + "】", _modulePath, _allowOpen, ritem.RealCollectionID, false,0);
                    rwin.Title = "实收信息：【" + ritem.Title + "】";
                    rwin.Show();
                    break;
                case "RealPayable":
                    spGetFina_RealPayableByCondition_Result pitem = SelectedItem as spGetFina_RealPayableByCondition_Result;
                    PayableInfoWindow pwin = new PayableInfoWindow(_moduleID, "实付信息：【" + pitem.Title + "】", _modulePath, _allowOpen, pitem.RealPayableID, false);
                    pwin.Title = "实付信息：【" + pitem.Title + "】";
                    pwin.Show();
                    break;
            }
        }
        private void InvoiceHyperlink_Click(object sender, RoutedEventArgs e)
        {
            string strUri = (string)((HyperlinkButton)sender).Tag;
            if (strUri != null)
            {
                this.NavigationService.Navigate(new Uri((strUri), UriKind.Relative));
            }
        }
    }
}
