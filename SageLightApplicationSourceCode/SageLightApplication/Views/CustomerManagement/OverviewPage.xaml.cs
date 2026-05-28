using System;
using System.Collections.Generic;
using System.Linq;
using System.ServiceModel.DomainServices.Client;
using System.Windows.Controls;
using System.Windows.Navigation;
using SageLightApplication.Helpers;
using SageLightApplication.Lib.Definitions;
using SageLightApplication.Models;
using SageLightApplication.Web.Models;
using SageLightApplication.Web.Services;

namespace SageLightApplication.Views.CustomerManagement
{
    public partial class OverviewPage : Page
    {
        #region 定义属性
        private string moduleID = string.Empty;
        //记录正在读取的操作有几项
        private int _inLoadingDomain = 0;
        //保存所有模块信息
        List<Sys_Module> _allSystemModule;
        private CustomerDomainContext _cdc = new CustomerDomainContext();
        private SystemDomainContext _sdc = new SystemDomainContext();

        //设置列出多少项记录
        private int _listItemCount = 20;
        #endregion

        #region 页面事件
        public OverviewPage()
        {
            InitializeComponent();
            bool isRole = GetUserPermission.IsInRole(1);
            bool[] getModulePermission = GetUserPermission.GetModulePermission("002002");
            bool isModulePermission = GetUserPermission.IsModulePermission("002002", Constants.UserPermission.CanLook);
        }

        // 当用户导航到此页面时执行。
        protected override void OnNavigatedTo(NavigationEventArgs e)
        { 
            if (!WebContext.Current.User.IsAuthenticated)
            {//未经验证用户身份
                //Todo:将替换成提示页面
                this.NavigationService.Navigate(new Uri("/Views/DefaultPage.xaml", UriKind.Relative));
            }
            else
            {//已验证用户身份
                if (this.NavigationContext.QueryString.ContainsKey("ID"))
                    this.moduleID = this.NavigationContext.QueryString["ID"];

                if (this.NavigationContext.QueryString.ContainsKey("Name"))
                    this.Title = this.NavigationContext.QueryString["Name"];
            }
        }

        private void Page_Loaded(object sender, System.Windows.RoutedEventArgs e)
        {
            myBusyIndicator.IsBusy = true;
            
            LoadAllModuleID();
        }

        private void LoadAllModuleID()
        {
            var querySysMenu = _sdc.Load(_sdc.GetSystemMenuQuery(WebContext.Current.User.UserRoles));
            querySysMenu.Completed += new EventHandler(QuerySysMenu_Completed);
        }

        private void LoadAllData()
        {
            Sys_Module menuData;
            string strUri;
            bool remoteOpen = false;

            List<short> custTypes = new List<short>();
            custTypes.Add(DataConfigModel.Instance.CustomerType["Service"]);
            custTypes.Add(DataConfigModel.Instance.CustomerType["Customer"]);
            custTypes.Add(DataConfigModel.Instance.CustomerType["CustomerAndService"]);

            //客户信息
            menuData = _allSystemModule.FirstOrDefault(c => c.ModuleID == DataConfigModel.Instance.ModuleIDByPage["CustomerPage"]);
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
                CustTabItem.Header = menuData.ModuleName;
                strUri = "/Views/" + string.Format(menuData.NavigateUri + "?ID={0}&Name={1}&Path={2}&Open={3}", menuData.ModuleID, menuData.ModuleName, menuData.FilePath, remoteOpen);
                CustHyperlink.Tag = strUri;

                _inLoadingDomain++;
                var query = this._cdc.spGetCust_OrganizationByCondition(WebContext.Current.User.UserID, WebContext.Current.User.isSupperUser, _listItemCount, 1, false, null);
                query.Completed += new EventHandler(QueryCust_Completed);
            }
            //合同
            menuData = null;
            menuData = _allSystemModule.FirstOrDefault(c => c.ModuleID == DataConfigModel.Instance.ModuleIDByPage["ContractPage"]);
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
                ContTabItem.Header = menuData.ModuleName;
                strUri = "/Views/" + string.Format(menuData.NavigateUri + "?ID={0}&Name={1}&Path={2}&Open={3}", menuData.ModuleID, menuData.ModuleName, menuData.FilePath, remoteOpen);
                ContHyperlink.Tag = strUri;

                _inLoadingDomain++;
                var queryCont = _cdc.MainGetContractByUserID(WebContext.Current.User.UserID, WebContext.Current.User.isSupperUser, _listItemCount, 0, false, null);
                queryCont.Completed += new EventHandler(QueryCont_Completed);
            }
            //渠道
            menuData = null;
            menuData = _allSystemModule.FirstOrDefault(c => c.ModuleID == DataConfigModel.Instance.ModuleIDByPage["SalesChannelPage"]);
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
                ChannelTabItem.Header = menuData.ModuleName;
                strUri = "/Views/" + string.Format(menuData.NavigateUri + "?ID={0}&Name={1}&Path={2}&Open={3}", menuData.ModuleID, menuData.ModuleName, menuData.FilePath, remoteOpen);
                ChannelHyperlink.Tag = strUri;

                _inLoadingDomain++;
                var queryChannel = _cdc.GetChannelByUserIDTopx(_listItemCount);
                queryChannel.Completed += new EventHandler(QueryChannel_Completed);
            }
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

        /// <summary>
        /// 对客户信息进行处理
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void QueryCust_Completed(object sender, EventArgs e)
        {
            try
            {
                _inLoadingDomain--;
                if (_inLoadingDomain == 0)
                {
                    myBusyIndicator.IsBusy = false;
                }
                InvokeOperation<List<spGetCust_OrganizationByCondition_Result>> result = (InvokeOperation<List<spGetCust_OrganizationByCondition_Result>>)sender;
                if (result.HasError)
                {
                    ErrorWindow.CreateNew(result.Error.InnerException);
                }
                else if (result.IsComplete)
                {
                    if (result.Value.Count >= 1)
                    {
                        List<spGetCust_OrganizationByCondition_Result> tempcos = result.Value;

                        CustList.ItemsSource = tempcos;
                    }
                }

            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.InnerException);
            }
        }

        /// <summary>
        /// 对合同信息进行处理
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void QueryCont_Completed(object sender, EventArgs e)
        {
            try
            {
                _inLoadingDomain--;
                if (_inLoadingDomain == 0)
                {
                    myBusyIndicator.IsBusy = false;
                }
                InvokeOperation<List<spGetContract_BaseInfoByCondition_Result>> result = (InvokeOperation<List<spGetContract_BaseInfoByCondition_Result>>)sender;
                if (result.HasError)
                {
                    ErrorWindow.CreateNew(result.Error.InnerException);
                }
                else if (result.IsComplete)
                {
                    if (result.Value.Count >= 1)
                    {
                        List<spGetContract_BaseInfoByCondition_Result> tempcos = result.Value;
                        ContList.ItemsSource = tempcos;
                    }
                }
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.InnerException);
            }
        }

        /// <summary>
        /// 对合同信息进行处理
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void QueryChannel_Completed(object sender, EventArgs e)
        {
            try
            {
                _inLoadingDomain--;
                if (_inLoadingDomain == 0)
                {
                    myBusyIndicator.IsBusy = false;
                }
                InvokeOperation<List<Cust_Channel>> result = (InvokeOperation<List<Cust_Channel>>)sender;
                if (result.HasError)
                {
                    ErrorWindow.CreateNew(result.Error.InnerException);
                }
                else if (result.IsComplete)
                {
                    if (result.Value.Count >= 1)
                    {

                        List<Cust_Channel> tempcos = result.Value;

                        ChannelList.ItemsSource = tempcos;
                    }
                }

            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.InnerException);
            }
        }

        private void CustList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            Sys_Module menuData = _allSystemModule.FirstOrDefault(c => c.ModuleID == DataConfigModel.Instance.ModuleIDByPage["CustomerPage"]);
            int id = 0;
            bool remoteOpen = false;
            ListBox tempLB = (ListBox)sender;
            id = ((spGetCust_OrganizationByCondition_Result)tempLB.SelectedItem).CustID;
            if (menuData.isRemoteOpen == true)
            {
                remoteOpen = true;
            }
            spGetCust_OrganizationByCondition_Result selectItem = CustList.SelectedItem as spGetCust_OrganizationByCondition_Result;
            CustomerWindow custWin = new CustomerWindow(menuData.ModuleID, menuData.ModuleName, menuData.FilePath, remoteOpen, id, -2);
            custWin.IsEditor = selectItem.IsEditor == 1 ? true : false;
            custWin.Show();
        }

        private void ContList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            Sys_Module menuData = _allSystemModule.FirstOrDefault(c => c.ModuleID == DataConfigModel.Instance.ModuleIDByPage["ContractPage"]);
            int id = 0;
            bool remoteOpen = false;
            ListBox tempLB = (ListBox)sender;
            id = ((spGetContract_BaseInfoByCondition_Result)tempLB.SelectedItem).ContractID;

            if (menuData.isRemoteOpen == true)
            {
                remoteOpen = true;
            }
            //string strUri = string.Format("/Views/CustomerManagement/ContractPage.xaml+ "?ID={0}&Name={1}&Path={2}&Open={3}&ContractID={4}", menuData.ModuleID, menuData.ModuleName, menuData.FilePath, remoteOpen, id.ToString());
            //this.NavigationService.Navigate(new Uri((strUri), UriKind.Relative));
            ContractWindow cw = new ContractWindow(menuData.ModuleID, menuData.ModuleName, menuData.FilePath, remoteOpen, id,0,0,string.Empty);
            cw.Show();
        }

        private void ChannelList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            Sys_Module menuData = _allSystemModule.FirstOrDefault(c => c.ModuleID == DataConfigModel.Instance.ModuleIDByPage["SalesChannelPage"]);
            int id = 0;
            bool remoteOpen = false;
            ListBox tempLB = (ListBox)sender;
            id = ((Cust_Channel)tempLB.SelectedItem).ChannelID;

            if (menuData.isRemoteOpen == true)
            {
                remoteOpen = true;
            }
            //string strUri = string.Format("/Views/CustomerManagement/SalesChannelPage.xaml" + "?ID={0}&Name={1}&Path={2}&Open={3}&ChannelID={4}", menuData.ModuleID, menuData.ModuleName, menuData.FilePath, remoteOpen, id.ToString());
            //this.NavigationService.Navigate(new Uri((strUri), UriKind.Relative));
            SalesChannelWindow scw = new SalesChannelWindow(menuData.ModuleID, menuData.ModuleName, menuData.FilePath, remoteOpen, id);
            scw.Show();
        }

        private void Hyperlink_Click(object sender, System.Windows.RoutedEventArgs e)
        {
            string strUri = (string)((HyperlinkButton)sender).Tag;
            if (strUri != null)
            {
                this.NavigationService.Navigate(new Uri((strUri), UriKind.Relative));
            }
        }
        #endregion

    }
}
