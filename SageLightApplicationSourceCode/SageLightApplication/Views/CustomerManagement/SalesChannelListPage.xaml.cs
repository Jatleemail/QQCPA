using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.ServiceModel.DomainServices.Client;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Navigation;
using SageLightApplication.Assets.Resources;
using SageLightApplication.Controls;
using SageLightApplication.Helpers;
using SageLightApplication.Lib.Definitions;
using SageLightApplication.Lib.Helper;
using SageLightApplication.Models;
using SageLightApplication.Web.Models;
using SageLightApplication.Web.Services;
using System.Windows.Data;
using System.Windows.Input;
using SageLightApplication.Lib.PopupMenu;
using System.Windows.Browser;

namespace SageLightApplication.Views.CustomerManagement
{
    public partial class SalesChannelListPage : Page
    {
        private SearchFilter sf = new SearchFilter();
        private string _moduleID = string.Empty;
        private string _modulePath = string.Empty;
        private bool _allowOpen = false;
        private int PevPageIndex = 0;
        public int PageSize
        {
            get
            {
                return int.Parse(PageStrings.SageLightPager_Size);
            }
        }
        private PagedCollectionView _pagerSource;

        public PagedCollectionView PagerSource
        {
            get { return _pagerSource; }
            set { _pagerSource = value; }
        }
        //数据源
        private ObservableCollection<spGetCust_ChannelByCondition_Result> _listInfoView = new ObservableCollection<spGetCust_ChannelByCondition_Result>();
        public ObservableCollection<spGetCust_ChannelByCondition_Result> ListInfoView
        {
            get
            {
                return _listInfoView;
            }
            set { _listInfoView = value; }
        }

        private CustomerDomainContext _cdc = new CustomerDomainContext();
        ProcedureDomainContext _proceduredc = new ProcedureDomainContext();
        //搜索条件集合
        List<SearchConditions> _scs = new List<SearchConditions>();
        //存放现在的搜索条件
        List<SearchConditions> _nameSearchConditions = new List<SearchConditions>();
        List<SearchConditions> _searchConditions = new List<SearchConditions>();

        #region 初始化页面
        public SalesChannelListPage()
        {
            InitializeComponent();
            myToolbar.ToolbarAction += new Controls.Toolbar.ToolbarClick(myToolbar_ToolbarAction);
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

        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            SetToobarInCustInf();
            SetPageData();
            ListDataPager.PageSize = PageSize;
            this.myToolbar.BBSButton.Visibility = Visibility.Collapsed; 
        }
        #endregion

        #region 设置页面内容

        /// <summary>
        /// 设置页面级数据
        /// </summary>
        private void SetPageData()
        {
            //刷新业务人员
            CommonDataModel.Instance.InitSaleUser();

            myBusyIndicator.IsBusy = true;
            //添加分类
            AddSearchConditions();
            HandleConditions(false);
        }

        private void DataPagerBindView(List<string> filter)
        {
            //查询该条件下所有数据量
            this._cdc.GetPagerItemsCountByFilter(WebContext.Current.User.isSupperUser, WebContext.Current.User.UserID, filter, "Cust_Channel", "ChannelID", c =>
            {
                if (c.IsComplete)
                {
                    List<int> _pageTotalList = new List<int>();
                    for (int i = 0; i < c.Value; i++)
                    {
                        _pageTotalList.Add(i);
                    }
                    _pagerSource = new PagedCollectionView(_pageTotalList);
                    ListDataPager.Source = _pagerSource; 
                    DataAccountText.Text = string.Format(OtherStrings.ListAccountString, _pageTotalList.Count);
                }
            }, null);
        }
        private void LoadData(int pageSize, int pageCurrent, List<string> filter)
        {
            //查询绑定的数据
            if (pageCurrent == -1)
            {
                pageCurrent = 0;
            }
            var query = this._cdc.GetChannelByUserID(WebContext.Current.User.UserID, WebContext.Current.User.isSupperUser, pageSize, pageCurrent + 1, true, filter);
            query.Completed += new EventHandler(Query_Completed);
        }
        /// <summary>
        /// 对合同信息进行处理
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Query_Completed(object sender, EventArgs e)
        {
            try
            {
                myBusyIndicator.IsBusy = false;
                InvokeOperation<List<spGetCust_ChannelByCondition_Result>> result = (InvokeOperation<List<spGetCust_ChannelByCondition_Result>>)sender;
                if (result.HasError)
                {
                    ErrorWindow.CreateNew(result.Error.InnerException);
                }
                else if (result.IsComplete)
                {
                    List<spGetCust_ChannelByCondition_Result> tempcos = result.Value;
                    ListInfoView.Clear();
                    foreach (spGetCust_ChannelByCondition_Result tempco in tempcos)
                    {
                        ListInfoView.Add(tempco);
                    }
                    ListDataGrid.ItemsSource = ListInfoView; 
                    PevPageIndex = 1;
                    ListDataGrid.UpdateLayout();
                }
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.InnerException);
            }
        }

        #endregion

        #region 页面事件响应

        #region 工具栏处理
        private void myToolbar_ToolbarAction(object sender, ToolbarEventArgs e)
        {
            if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Create)
            {
                //string strUri = string.Format("/Views/CustomerManagement/SalesChannelPage.xaml" + "?ID={0}&Name={1}&Path={2}&Open={3}&ChannelID={4}", _moduleID, Title, _modulePath, _allowOpen, -1);
                //this.NavigationService.Navigate(new Uri((strUri), UriKind.Relative));
                SalesChannelWindow sw = new SalesChannelWindow(_moduleID, Title, _modulePath, _allowOpen, -1);
                sw.IsEditor = true;
                sw.Show();
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Modify)
            {

            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Delete)
            {
                DeleteData();
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Refresh)
            {
                myToolbar_ToolbarAction(sender, new ToolbarEventArgs(Constants.ToolbarAction.Cancel, string.Empty));
                SetPageData();
                SetButtonStatus();
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Export)
            {
                _cdc.ExportChannelExcelFile(WebContext.Current.User.UserID, WebContext.Current.User.isSupperUser, 0, false, null,                     
                    s =>
                        {
                            if (!s.HasError)
                            {
                                HtmlPage.Window.Eval("window.location.href='" + s.Value + "'");
                            }
                        }, null);
            }
        }
        void DeleteData()
        {
            if (ListDataGrid.SelectedItem != null)
            {
                MessageBoxResult result = MessageBox.Show(string.Format(PageStrings.SalesChannelListPage_DeleteingItem, (ListDataGrid.SelectedItem as spGetCust_ChannelByCondition_Result).Name), OtherStrings.MessageBox_Title, MessageBoxButton.OKCancel);
                if (result == MessageBoxResult.OK)
                {
                    spGetCust_ChannelByCondition_Result cc = (ListDataGrid.SelectedItem as spGetCust_ChannelByCondition_Result);
                    _cdc.HasSameNameItem("Cust_Channel", cc.ChannelID, c =>
                    {
                        if (c.Value)
                        {
                            myBusyIndicator.IsBusy = false;
                            MessageBox.Show(PageStrings.SalesChannelListPage_Reduplicate, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                        }
                        else
                        {
                            if (cc != null)
                            {
                                _proceduredc.DeleteProcedure("Cust_Channel", cc.ChannelID, " and ChannelID=Cast(" + cc.ChannelID + " as nvarchar)", lo =>
                                {
                                    if (lo.IsComplete)
                                    {
                                        if (lo.Value)
                                        {
                                            MessageBox.Show(PageStrings.SalesChannelListPage_DeleteSuccess);
                                            HandleConditions(false);
                                        }
                                        else
                                        {
                                            MessageBox.Show(PageStrings.CustomerListPage_Reduplicate);
                                        }
                                    }
                                }, null);
                            }
                        }
                    }, null);
                }
            }
        }
        /// <summary>
        /// 删除返回操作
        /// </summary>
        /// <param name="submitOperation"></param>
        private void ChannelDeleteCallback(SubmitOperation submitOperation)
        {
            if (submitOperation != null)
            {
                if (submitOperation.IsComplete)
                {
                    myBusyIndicator.IsBusy = false;
                    if (submitOperation.HasError)
                    {
                        ErrorWindow.CreateNew(submitOperation.Error.Message);
                    }
                    else
                    {
                        MessageBox.Show(PageStrings.SalesChannelListPage_DeleteSuccess, OtherStrings.MessageBox_Title, MessageBoxButton.OK);
                        ListDataGrid.SelectedIndex = -1;
                        SetPageData();
                    }
                }
                else if (submitOperation.HasError)
                {
                    ErrorWindow.CreateNew(submitOperation.Error.Message);
                }
            }
        }

        #region 初始化工具栏按钮
        private void SetToobarInCustInf()
        {
            myToolbar.CreateButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.ModifyButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.DeleteButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.SaveButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.CancelButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.RefreshButton.Visibility = System.Windows.Visibility.Visible;
            myToolbar.SaveButton.Visibility = System.Windows.Visibility.Collapsed;
            bool[] _userPermissions = GetUserPermission.GetModulePermission(_moduleID);
            if (_userPermissions.Length > 0)
            {
                if (!_userPermissions[1])
                {
                    //无新增权限
                    myToolbar.CreateButton.Visibility = System.Windows.Visibility.Collapsed;
                    myToolbar.SaveButton.Visibility = System.Windows.Visibility.Collapsed;
                }
                //if (!_userPermissions[2])
                {
                    //无修改权限
                    myToolbar.ModifyButton.Visibility = System.Windows.Visibility.Collapsed;
                    myToolbar.SaveButton.Visibility = System.Windows.Visibility.Collapsed;
                }
                if (!_userPermissions[3])
                {
                    //无删除权限
                    myToolbar.DeleteButton.Visibility = System.Windows.Visibility.Collapsed;
                }
            }
                //隐藏操作按钮
            myToolbar.PrintButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.ExportButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.BackButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.GotoButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.StartButton.Visibility = System.Windows.Visibility.Collapsed;
            myToolbar.ExportButton.Visibility = System.Windows.Visibility.Visible;
            //初始化操作按钮状态
            SetButtonStatus();
        }

        /// <summary>
        /// 初始化操作按钮状态
        /// </summary>
        private void SetButtonStatus()
        {
            myToolbar.CreateButton.IsEnabled = true;
            myToolbar.ModifyButton.IsEnabled = true;
            myToolbar.SaveButton.IsEnabled = false;
            myToolbar.CancelButton.IsEnabled = false;
            myToolbar.DeleteButton.IsEnabled = true;
            if (this._cdc.HasChanges) myToolbar.CancelButton.IsEnabled = true;
            //myBusyIndicator.IsBusy = false;
        }
        #endregion
        #endregion

        private void ChannelHyperLink_Click(object sender, RoutedEventArgs e)
        {
            ShowChannelWindow((int)(sender as HyperlinkButton).Tag);
        }
        void ShowChannelWindow(int channelID)
        {
            spGetCust_ChannelByCondition_Result selectItem = ListDataGrid.SelectedItem as spGetCust_ChannelByCondition_Result;
            SalesChannelWindow custWin = new SalesChannelWindow(_moduleID, Title, _modulePath, _allowOpen, channelID);
            custWin.IsEditor = selectItem.IsEditor == 1 ? true : false;
            custWin.Show();
        }
        private void SearchToolbar_ToolbarAction(object sender, ToolbarEventArgs e)
        {
            if (e.ToolbarAction == Constants.ToolbarAction.Search)
            {
                string tempStext = (string)e.Content;
                SearchConditions tempscs;
                SearchCondition tempsc;
                _nameSearchConditions = new List<SearchConditions>();
                if (!string.IsNullOrEmpty(tempStext))
                {
                    tempscs = new SearchConditions();
                    tempscs.Title = "Name";
                    tempscs.Name = "Name";
                    //添加条件
                    tempsc = new SearchCondition();
                    tempsc.Value = tempStext;
                    tempscs.Conditions.Add(tempsc);

                    _nameSearchConditions.Add(tempscs);
                }
            }
            PevPageIndex = 0;
            HandleConditions(false);
        }

        private void CustSearchBox_SelectionChanged(object sender, SearchConditionsEventArgs e)
        {
            List<SearchConditions> tempscsr = e.SearchConditions;
            if (tempscsr != null)
            {
                if (tempscsr.Count >= 1)
                {
                    _searchConditions = tempscsr;
                }
                else
                {
                    _searchConditions = null;
                }
            }
            else
            {
                _searchConditions = null;
            }
            PevPageIndex = 0;
            HandleConditions(false);
        }

        #endregion

        #region 页面处理方法

        /// <summary>
        /// 判断分类是否在分类组里
        /// </summary>
        /// <param name="conditions"></param>
        /// <param name="name"></param>
        /// <returns></returns>
        private int ConditionsContains(List<SearchConditions> conditions, string name)
        {
            int result = -1;
            bool withName = false;
            foreach (SearchConditions tempscs in conditions)
            {
                result++;
                if (tempscs.Title.Equals(name, StringComparison.OrdinalIgnoreCase))
                {
                    withName = true;
                    break;
                }

            }
            if (withName == false)
            {
                result = -1;
            }
            return result;
        }

        /// <summary>
        ///判断条件是否在分类里
        /// </summary>
        /// <param name="conditions">条件集合</param>
        /// <param name="valueCaption">查找的条件值</param>
        /// <param name="toValueCaption">查找的条件第2值，若没有填""</param>
        /// <returns></returns>
        private int ConditionContains(List<SearchCondition> conditions, string valueCaption, string toValueCaption)
        {
            int result = -1;
            bool withName = false;
            foreach (SearchCondition tempscs in conditions)
            {
                result++;
                if (tempscs.ValueCaption.Equals(valueCaption, StringComparison.OrdinalIgnoreCase) &&
                    tempscs.ToValueCaption.Equals(toValueCaption, StringComparison.OrdinalIgnoreCase))
                {
                    withName = true;
                    break;
                }

            }
            if (withName == false)
            {
                result = -1;
            }
            return result;
        }

        //添加筛选分类条件
        private void AddSearchConditions()
        {
            SearchConditions tempscs=null;
            SearchCondition tempsc=null;
            ObservableCollection<spGetCust_ChannelByCondition_Result> tempCOs = ListInfoView;
            try
            {
                _scs.Clear();
                if (WebContext.Current.User.isSupperUser)
                {
                    _scs = sf.AddSalesSearchConditions("Sales", _scs, tempscs, tempsc);
                }
                _scs = sf.AddSourceSearchConditions("Source", _scs, tempscs, tempsc);
                _scs = sf.AddChannelOrganizationTypeSearchConditions(_scs, tempscs, tempsc);
                //_scs = sf.AddDateSearchConditions("date", _scs, tempscs, tempsc);
                foreach (SearchConditions tscs in _scs)
                {
                    tscs.Priority = tscs.Conditions.Count;
                }

                CustSearchBox.Conditions = _scs;
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.Message);
            }
        }
        private List<string> GetFilters()
        {
            List<string> filters = new List<string>();
            filters.Clear();
            List<SearchConditions> conditions = new List<SearchConditions>();
            //联合条件
            if (_nameSearchConditions != null)
            {
                conditions.AddRange(_nameSearchConditions);
            }
            if (_searchConditions != null)
            {
                conditions.AddRange(_searchConditions);
            }
            foreach (SearchConditions tempr in conditions)
            {
                switch (tempr.Name)
                {
                    case "Name":
                        filters.Add(sf.FilterCombination("Name:", tempr.Conditions));
                        break;
                    case "OrganizationType":
                        filters.Add(sf.FilterCombination("OrganizationType:", tempr.Conditions));
                        break;
                    case "Source":
                        filters.Add(sf.FilterCombination("Source:", tempr.Conditions));
                        break;
                    case "Sales":
                        filters.Add(sf.FilterCombination("Sales:", tempr.Conditions));
                        break;
                    case "date":
                        filters.Add(sf.FilterCombination("CreateTime:", tempr.Conditions));
                        break;
                }
            }
            //if (!WebContext.Current.User.isSupperUser)
            //{
            //    filters.Add("Sales|or:" + WebContext.Current.User.UserID);
            //}
            return filters;
        }
        //处理筛选条件
        private void HandleConditions(bool isPagerChanged)
        {
            List<string> filters = GetFilters();
            if (!isPagerChanged)
            {
                DataPagerBindView(filters);
            }
            LoadData(this.PageSize, ListDataPager.PageIndex, filters);
        }
        void imgShare_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            spGetCust_ChannelByCondition_Result selectItem = ListDataGrid.SelectedItem as spGetCust_ChannelByCondition_Result;
            if (selectItem != null)
            {
                Windows.ShareWindow window = new Windows.ShareWindow(selectItem.ChannelID, Windows.ShareTable.Cust_Channel);
                window.Show();
            }
        }
        void Menu_RemoveItem(object sender, MouseButtonEventArgs e)
        {

            DeleteData();
        }
        void Menu_ModifyItem(object sender, MouseButtonEventArgs e)
        {
            spGetCust_ChannelByCondition_Result selectItem = ListDataGrid.SelectedItem as spGetCust_ChannelByCondition_Result;
            if (selectItem != null)
            {
                ShowChannelWindow(selectItem.ChannelID);
            }
        }
        #endregion

        SageLightPopupMenu popupMenu;
        private void imgMenu_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            //点击菜单按钮时，加载按钮，弹出菜单
            popupMenu = lstPopupMenu;
            popupMenu.Items.Clear();
            if (WebContext.Current.User.isSupperUser)
            {
                MenuSettings.AddItemToMenus(popupMenu, 0, "ShareItemMenu", "共享设置", false, imgShare_MouseLeftButtonUp, "/Assets/Resources/Icons/MenuIcon/Increase.png");
                MenuSettings.AddItemToMenus(popupMenu, 1, "ModifyItemMenu", "修    改", false, Menu_ModifyItem, "/Assets/Resources/Icons/ActionIcon/edit.png");
                MenuSettings.AddItemToMenus(popupMenu, 2, "RemoveItemMenu", "删    除", false, Menu_RemoveItem, "/Assets/Resources/Icons/ActionIcon/delete.png");
                if (popupMenu.Items.Count > 0)
                {
                    popupMenu.TriggerLeftClick(sender, sender, e);
                }
            }
            else
            {
                spGetCust_ChannelByCondition_Result selectItem = ListDataGrid.SelectedItem as spGetCust_ChannelByCondition_Result;
                if (selectItem != null)
                {
                    if (selectItem != null)
                    {
                        if (selectItem.CreateUserID == WebContext.Current.User.UserID)
                        {
                            MenuSettings.AddItemToMenus(popupMenu, 0, "ShareItemMenu", "共享设置", false, imgShare_MouseLeftButtonUp, "/Assets/Resources/Icons/MenuIcon/Increase.png");
                            MenuSettings.AddItemToMenus(popupMenu, 1, "ModifyItemMenu", "修    改", false, Menu_ModifyItem, "/Assets/Resources/Icons/ActionIcon/edit.png");
                            MenuSettings.AddItemToMenus(popupMenu, 2, "RemoveItemMenu", "删    除", false, Menu_RemoveItem, "/Assets/Resources/Icons/ActionIcon/delete.png");
                        }
                        else if (selectItem.EditorID.Contains(WebContext.Current.User.UserID.ToString()))
                        {
                            MenuSettings.AddItemToMenus(popupMenu, 0, "ModifyItemMenu", "修    改", false, Menu_ModifyItem, "/Assets/Resources/Icons/ActionIcon/edit.png");
                        }
                        if (popupMenu.Items.Count > 0)
                        {
                            popupMenu.TriggerLeftClick(sender, sender, e);
                        }
                    }
                }
            }
        }

        private void ListDataPager_PageIndexChanged(object sender, EventArgs e)
        {
            if (PevPageIndex > 0)
            {
                HandleConditions(true);
            }
        }
    }

}
