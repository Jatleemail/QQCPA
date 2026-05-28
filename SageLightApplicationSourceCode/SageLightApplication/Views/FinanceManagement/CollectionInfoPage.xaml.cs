using System;
using System.Collections.Generic;
using System.Linq;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Navigation;
using SageLightApplication.Lib.Helper;
using SageLightApplication.Helpers;
using SageLightApplication.Web.Services;
using SageLightApplication.Web.Models;
using System.ComponentModel;
using System.ServiceModel.DomainServices.Client;
using System.Collections;

namespace SageLightApplication.Views.FinanceManagement
{
    public partial class CollectionInfoPage : Page
    {

        #region 属性
        public string ModuleID = string.Empty;
        private string _financeModulePath = string.Empty;
        public string FinanceModulePath
        {
            get { return _financeModulePath; }
            set { _financeModulePath = value; }
        }
        private bool _allowOpen = false;
        public bool AllowOpen
        {
            get { return _allowOpen; }
            set { _allowOpen = value; }
        }
        private IFinanceControl _currentTabControl;
        private FinanceDomainContext _financeContext = new FinanceDomainContext();
        private int _realCollectionID;
        public int RealCollectionID
        {
            get { return _realCollectionID; }
            set { _realCollectionID = value; }
        }
        #endregion 

        #region 初始化数据，构造函数
        public CollectionInfoPage()
        {
            InitializeComponent();
            FinanceToolbar.ToolbarAction += new Controls.Toolbar.ToolbarClick(FinanceToolbar_ToolbarAction);
            this.DataContext = this;
            BasicInfoControl.ParentPage = this;
            ReceivedInfoControl.ParentPage = this;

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
                    this.ModuleID = this.NavigationContext.QueryString["ID"];

                if (this.NavigationContext.QueryString.ContainsKey("Name"))
                    this.Title = this.NavigationContext.QueryString["Name"];

                if (this.NavigationContext.QueryString.ContainsKey("Path"))
                    this._financeModulePath = this.NavigationContext.QueryString["Path"];

                if (this.NavigationContext.QueryString.ContainsKey("Open"))
                    this._allowOpen = this.NavigationContext.QueryString["Open"].ToLower() == "true" ? true : false;

                if (this.NavigationContext.QueryString.ContainsKey("RealCollectionID"))
                    int.TryParse(this.NavigationContext.QueryString["RealCollectionID"], out _realCollectionID);

            }
        }

        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            _currentTabControl = (IFinanceControl)BasicInfoControl;        
            SetToolbar();
            //初始化页面时，保存按钮禁用
            this.FinanceToolbar.SaveButton.IsEnabled = false;

        }

        private void SetToolbar()
        {
            FinanceToolbar.CollapsedAllButton();
            if (_currentTabControl == null) return;
            ((IFinanceControl)_currentTabControl).RealCollectionID = _realCollectionID;
            bool[] _userPermissions = GetUserPermission.GetModulePermission(ModuleID + _currentTabControl.ModuleSubID);
            if (_userPermissions[1])
            {
                //有新增权限
                FinanceToolbar.CreateButton.Visibility = System.Windows.Visibility.Visible;
                FinanceToolbar.SaveButton.Visibility = System.Windows.Visibility.Visible;
            }
            if (_userPermissions[2])
            {
                //有修改权限
                FinanceToolbar.ModifyButton.Visibility = System.Windows.Visibility.Visible;
                FinanceToolbar.SaveButton.Visibility = System.Windows.Visibility.Visible;
            }
            if (_userPermissions[3])
            {
                //有删除权限
                FinanceToolbar.DeleteButton.Visibility = System.Windows.Visibility.Visible;
            }
            FinanceToolbar.BackButton.Visibility = System.Windows.Visibility.Visible;
            FinanceToolbar.RefreshButton.Visibility = Visibility.Visible;
        }

        #endregion

        #region 事件处理
        //Toolbar菜单选择处理
        private void FinanceToolbar_ToolbarAction(object sender, ToolbarEventArgs e)
        {
            if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Create)
            {
                this._currentTabControl.CreateData();
                this.FinanceToolbar.ModifyButton.IsEnabled = false;
                this.FinanceToolbar.SaveButton.IsEnabled = true;
                
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Modify)
            {
                _currentTabControl.ModifyData();
                this.FinanceToolbar.SaveButton.IsEnabled = true;
                this.FinanceToolbar.CreateButton.IsEnabled = false;
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Save)
            {
                _currentTabControl.SaveData();
                this.FinanceToolbar.CreateButton.IsEnabled = true;
                this.FinanceToolbar.SaveButton.IsEnabled = false;
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Delete)
            {
                _currentTabControl.DeleteData();
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Back)
            {
                //返回项目列表
                if (this.NavigationService.CanGoBack)
                {
                    this.NavigationService.GoBack();
                }
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Refresh)
            {
                //Todo:Refresh current data
                _currentTabControl.RefreshData();
            }
            else if(e.ToolbarAction==Lib.Definitions.Constants.ToolbarAction.Cancel)
            {
                //取消操作
                _currentTabControl.Cancel();
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Start)
            {
                
            }
            else if (e.ToolbarAction == Lib.Definitions.Constants.ToolbarAction.Goto)
            {
                
            }
        }

        //TabContrl选择操作
        private void FinanceTabControl_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (FinanceTabControl == null) return;
            if (FinanceTabControl.SelectedItem == RealCollectionItem)
            {
                //实际收款信息                
                _currentTabControl = (IFinanceControl)BasicInfoControl;
            }
            else if (FinanceTabControl.SelectedItem == HasReceiveItem)
            {
                //已经收款信息
                _currentTabControl = (IFinanceControl)ReceivedInfoControl;
            }
            SetToolbar();
        }

        #endregion


    }
}
