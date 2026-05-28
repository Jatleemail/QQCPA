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
using System.Windows.Data;
using SageLightApplication.Web.Services;
using SageLightApplication.Web.Models;
using System.Collections.ObjectModel;
using SageLightApplication.Lib.Definitions;
using System.ServiceModel.DomainServices.Client;
using SageLightApplication.Models;
using SageLightApplication.Helpers;
using SageLightApplication.Assets.Resources;

namespace SageLightApplication.Views.PersonnelManagement
{
    public partial class InformationListPage : Page
    {
        #region 属性定义
        private string _moduleID = string.Empty;
        private string _modulePath = string.Empty;
        private bool _allowOpen = false;
        private List<int> itemCount = new List<int>();
        
       private string userID = WebContext.Current.User.UserID.ToString();
        private SystemDomainContext _sdc = new SystemDomainContext();
        //通知通告
        public ObservableCollection<Sys_Information> _informationList =
            new ObservableCollection<Sys_Information>();
        private PagedCollectionView _informationView;
        /// <summary>
        /// 通知通告信息
        /// </summary>     
        private bool _isDeleteItem;
        #endregion

        #region  初始化以及构造函数
        public InformationListPage()
        {
            InitializeComponent();
            CommonDataModel.Instance.InitInstitutionData();
            myToolbar.ToolbarAction += new Controls.Toolbar.ToolbarClick(myToolbar_ToolbarAction);

            //分页控件索引改变事件
            this.InfoDataPager.PageIndexChanged += (s, e) =>
            {
                this.Cursor = Cursors.Wait;
                _sdc.Load<Sys_Information>(_sdc.GetMyEntitiesQuery(20, ((DataPager)s).PageIndex + 1), lo =>
                {
                    if (!lo.HasError)
                    {
                        PagedCollectionView pcv = new PagedCollectionView(lo.Entities);
                        this.InformationListDataGrid.ItemsSource = pcv;
                        this.Cursor = Cursors.Arrow;
                    }
                }, null);
            };
        }
        #endregion

        #region 数据加载
        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            SetToobar();

        }
        private void InformationListDataGrid_Loaded(object sender, RoutedEventArgs e)
        {
            this.Cursor = Cursors.Wait;
            _sdc.GetEntityTotalPages(20, s =>
            {
                if (!s.HasError)
                {
                    int totalPagers = s.Value;
                    for (int i = 1; i <= totalPagers; i++)
                    {
                        itemCount.Add(i);
                    }
                    PagedCollectionView pcv = new PagedCollectionView(itemCount);
                    pcv.PageSize = 20;
                    this.InfoDataPager.Source = pcv;
                }
            }, null);
        }
      
        #endregion
        #region 事件处理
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
        void myToolbar_ToolbarAction(object sender, Lib.Helper.ToolbarEventArgs e)
        {
            if (e.ToolbarAction == Constants.ToolbarAction.Create)
            {
                string strUri = string.Format("/Views/PersonnelManagement/InformationInfoPage.xaml" + "?ID={0}&Name={1}&Path={2}&Open={3}", _moduleID, Title, _modulePath, _allowOpen);
                this.NavigationService.Navigate(new Uri((strUri), UriKind.Relative));
                myToolbar.SaveButton.IsEnabled = true;
            }
            else if(e.ToolbarAction==Constants.ToolbarAction.Delete)
            {
                if (InformationListDataGrid.SelectedItem != null)
                {
                    Sys_Information selectItem = InformationListDataGrid.SelectedItem as Sys_Information;
                    MessageBoxResult result = MessageBox.Show(string.Format(PageStrings.SystemInformation_DeleteingItem, selectItem.Title), OtherStrings.MessageBox_Title, MessageBoxButton.OKCancel);
                    if (result == MessageBoxResult.OK)
                    {
                        myBusyIndicator.IsBusy = true;
                        //调用存储过程删除一个项目,如果成功删除，则从数据集合中移除该项目
                        _sdc.Sys_Informations.Remove(selectItem);
                        _sdc.SubmitChanges(c =>
                        {
                            if (c.IsComplete)
                            {
                                _informationView.Remove(selectItem);
                            }
                            myBusyIndicator.IsBusy = false;
                        }, null);
                    }
                }
            }
            else if(e.ToolbarAction==Constants.ToolbarAction.Refresh)
            {
                SearchInformation();
            }
        }
        private void InformationHyperLink_Click(object sender, RoutedEventArgs e)
        {
            string strUri = string.Format("/Views/PersonnelManagement/InformationInfoPage.xaml" + "?ID={0}&Name={1}&Path={2}&Open={3}&InformationID={4}", _moduleID, Title, _modulePath, _allowOpen, (sender as HyperlinkButton).Tag.ToString());
            this.NavigationService.Navigate(new Uri((strUri), UriKind.Relative));
        }
        private void InformationListDataGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if(_informationList.Count>0)
            {
                if (WebContext.Current.User.UserID != (InformationListDataGrid.SelectedItem as Sys_Information).CreateUserID)
                {
                    this.myToolbar.DeleteButton.Visibility = Visibility.Collapsed;
                }
                else
                {
                    this.myToolbar.DeleteButton.Visibility = Visibility.Visible;
                }
            }
           
        }
        #endregion


        #region 设置页面内容
        /// <summary>
        /// 控制菜单控件
        /// </summary>
        private void SetToobar()
        {
            myToolbar.CollapsedAllButton();
            bool[] _userPermissions = GetUserPermission.GetModulePermission(_moduleID);
            if (_userPermissions[1])
            {
                //新增权限
                myToolbar.CreateButton.Visibility = System.Windows.Visibility.Visible;
            }
            if (_userPermissions[2])
            {
                //修改权限
                //myToolbar.ModifyButton.Visibility = System.Windows.Visibility.Visible;
            }
            if (_userPermissions[3])
            {
                //删除权限
                myToolbar.DeleteButton.Visibility = System.Windows.Visibility.Visible;
            }
            //初始化操作按钮状态
            myToolbar.RefreshButton.Visibility = Visibility.Visible;
            SetButtonStatus();
        }

        /// <summary>
        /// 初始化操作按钮状态
        /// </summary>
        private void SetButtonStatus()
        {
            myToolbar.CreateButton.IsEnabled = true;
            myToolbar.ModifyButton.IsEnabled = false;
            myToolbar.SaveButton.IsEnabled = false;
            myToolbar.DeleteButton.IsEnabled = true;
            myToolbar.CancelButton.IsEnabled = false;
            if (this._sdc.HasChanges) myToolbar.CancelButton.IsEnabled = true;
            myBusyIndicator.IsBusy = false;
        }

        #endregion

       
        #region 功能方法
        //查找通知通告信息
        private void SearchInformation()
        {
            //myBusyIndicator.IsBusy =true;
            //LoadOperation<Sys_Information> lo = _sdc.Load(_sdc.GetSys_InformationByToUserIDQuery(userID));
            //lo.Completed += (s, eve) =>
            //{
            //    _informationList.Clear();
            //    IEnumerator<Sys_Information> ie = lo.Entities.GetEnumerator();
            //    if (lo.Entities.Count() > 0)
            //    {
            //        while (ie.MoveNext())
            //        {
            //            _informationList.Add(ie.Current);
            //        }
            //        this.InformationListDataGrid.ItemsSource = InformationiView;
            //        this.InfoDataPager.Source = InformationiView;

            //    }
            //    myBusyIndicator.IsBusy = false;
            //};
            
        }
        #endregion

        private void button1_Click(object sender, RoutedEventArgs e)
        {
           
        }
    }
}
