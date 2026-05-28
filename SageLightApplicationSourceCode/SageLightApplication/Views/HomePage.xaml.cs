using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Navigation;
using SageLightApplication.Models;
using SageLightApplication.Assets.Resources;
using System.ServiceModel.DomainServices.Client.ApplicationServices;
using System.Globalization;
using SageLightApplication.Windows;
using System.Windows.Data;
using SageLightApplication.Controls;
using SageLightApplication.Lib.Helper;
using SageLightApplication.TaskManager;
using System.Collections.Generic;
using SageLightApplication.Web.Models;
using SageLightApplication.Web.Services;
using System.Linq;
using System.Threading;

namespace SageLightApplication.Views
{
    public partial class HomePage : Page
    {
        private bool _isOpenQQWin = false;
        private const double _floatableWinWidth = 270.0;
        private const double _floatableWinHeight = 450.0;
        private TaskExcution exe = new TaskExcution();
        private TaskInfo info;
        public HomePage()
        {
            InitializeComponent();
            this.Title = PageStrings.HomePage_Title;

            WebContext.Current.Authentication.LoggedIn += this.Authentication_LoggedIn;
            WebContext.Current.Authentication.LoggedOut += this.Authentication_LoggedOut;

            if (SystemMenuControl != null)
                SystemMenuControl.SelectedMenuChangedEvent += new Controls.SystemMenu.SelectedMenuChanged(SetNavFramePage);

            //InitializeData();
        }

        private void InitializeData()
        {
            CommonDataModel.Instance.InitRegionData();
            CommonDataModel.Instance.InitOrganizationData();
            CommonDataModel.Instance.InitSysRole();
            CommonDataModel.Instance.InitSupperUser();
        }

        // 当用户导航到此页面时执行。
        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            if (!WebContext.Current.User.IsAuthenticated)
            {
                //未经验证用户身份
                //Todo:将替换成提示页面
                //this.NavigationService.Navigate(new Uri("/DefaultPage", UriKind.RelativeOrAbsolute));               
            }
            UpdateLoginState();
        }

        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            HeadImage.DataContext = HeadImageModel.Instance;
            Binding tempBinding = new Binding();
            tempBinding.Path = new PropertyPath("CurrentHeadImage");
            tempBinding.Mode = BindingMode.OneWay;
            HeadImage.SetBinding(Image.SourceProperty, tempBinding);


            string strUri = "/Views/IntroductionPage.xaml";
            PageFrame.Source = new System.Uri(strUri, System.UriKind.RelativeOrAbsolute);

            //默认调出登录框
            if (WebContext.Current.User.UserID == 0)
            {
                LoginButton_Click(null, new RoutedEventArgs());
            }
            //启动任务管理器
            exe.StartTaskMgrService();
        }
        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            if (SystemMenuControl != null)
                SystemMenuControl.SelectedMenuChangedEvent -= new Controls.SystemMenu.SelectedMenuChanged(SetNavFramePage);
        }

        /// <summary>
        /// 打开对应页面
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void SetNavFramePage(object sender, RoutedPropertyChangedEventArgs<object> e)
        {
            if (sender == null) return;
            try
            {
                SystemMenuModel menuData = ((TreeView)sender).SelectedItem as SystemMenuModel;
                if (menuData != null)
                {
                    string strUri = string.Empty;
                    if (menuData.ModuleID == DataConfigModel.Instance.ModuleIDByPage["PersonUserEditPage"].ToString())
                    {
                        //string strUri = string.Format("/Views/SystemManagement/UserEditPage.xaml" + "?ID={0}&Name={1}&Path={2}&Open={3}&UserID={4}", menuData.ModuleID, menuData.ModuleName, menuData.FilePath, menuData.RemoteOpen, WebContext.Current.User.UserID);
                        strUri = "/Views/" + string.Format(menuData.NavigateUri + "?ID={0}&Name={1}&Path={2}&Open={3}&UserID={4}", menuData.ModuleID, menuData.ModuleName, menuData.FilePath, menuData.RemoteOpen, WebContext.Current.User.UserID);
                        PageFrame.Source = new System.Uri(strUri, System.UriKind.RelativeOrAbsolute);
                        return;
                    }
                    strUri = "/Views/" + string.Format(menuData.NavigateUri + "?ID={0}&Name={1}&Path={2}&Open={3}", menuData.ModuleID, menuData.ModuleName, menuData.FilePath, menuData.RemoteOpen);
                    PageFrame.Source = new System.Uri(strUri, System.UriKind.RelativeOrAbsolute);
                }
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.Message);
            }
        }


        /// <summary>
        /// 登录
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void LoginButton_Click(object sender, RoutedEventArgs e)
        {
            LoginWindow lw = new LoginWindow();
            lw.Show();
            lw.Unloaded += (s, te) =>
                {
                    if (WebContext.Current.User.IsAuthenticated)
                    {                       
                        //更新头像
                        HeadImageModel.Instance.UpdateCurrentUser(WebContext.Current.User.UserGUID, this.Dispatcher);
                        //初始化人员信息
                        CommonDataModel.Instance.InitUsers();
                        //初始化获取提示消息任务
                        info = exe.OnCreateTask(Guid.NewGuid(), TaskType.Cycle, new TimeSpan(0,0,3), DateTime.MinValue, null);
                        info.Handler = new SageTasksHandler(MessagePopup);
                        exe.OnAddToTaskPool(info);
                    }
                };
        }
        private SystemDomainContext _sdc = new SystemDomainContext();
        /// <summary>
        /// 获取消息，弹出Popup提示信息
        /// </summary>
        /// <param name="list"></param>
        public void MessagePopup(List<TaskParams> list)
        {
            int i = 0;
            //查询最新消息,参数：UserId,详细信息ID，状态：0，已发送；1，已接收；2：已读取
            var lo = this._sdc.Load(this._sdc.spGetInformationDetailByToUserID_ProcedureQuery(WebContext.Current.User.UserID, -1, 0));
            lo.Completed += (s, eve) =>
            {
                if (i == 0)
                {
                    spGetInformationByToUserID_Result entity = lo.Entities.OrderByDescending(it => it.CreateTime).FirstOrDefault();
                    if (entity != null)
                    {
                        this.Dispatcher.BeginInvoke((Action)delegate()
                        {
                            PopupMessageCtl popupmessageCtl = new PopupMessageCtl();
                            popupmessageCtl.PageFrame = PageFrame;
                            popupmessageCtl.DetailID = entity.DetailID;
                            popupmessageCtl.MessageTitle = entity.Title;
                            popupmessageCtl.MessageContent = entity.Information;
                            popupmessageCtl.Uri = entity.Uri;
                            MessageWindow.Children.Add(popupmessageCtl);
                            //更新状态为：已接收
                            _sdc.spSys_InformationDetailHandleProcedure(1, entity.DetailID, "EDIT");
                        });
                    }
                    i++;
                }
            };
        }
        /// <summary>
        /// 注销
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void LogoutButton_Click(object sender, RoutedEventArgs e)
        {
            WebContext.Current.Authentication.Logout(logoutOperation =>
            {
                //更新头像
                HeadImageModel.Instance.UpdateCurrentUser(WebContext.Current.User.UserGUID, this.Dispatcher);
              
                if (logoutOperation.HasError)
                {
                    ErrorWindow.CreateNew(logoutOperation.Error);
                    logoutOperation.MarkErrorAsHandled();
                }
            }, null);

        }

        private void Authentication_LoggedIn(object sender, AuthenticationEventArgs e)
        {
            this.UpdateLoginState();
        }

        private void Authentication_LoggedOut(object sender, AuthenticationEventArgs e)
        {
            this.UpdateLoginState();

            string strUri = "/Views/IntroductionPage.xaml";
            PageFrame.Source = new System.Uri(strUri, System.UriKind.RelativeOrAbsolute);
            SystemMenuControl.RefreshSystemMenu();
        }

        private void UpdateLoginState()
        {
            if (WebContext.Current.User.IsAuthenticated)
            {
                //this.WelcomeText.Text = string.Format(
                //    CultureInfo.CurrentUICulture,
                //    WindowStrings.LoginWindow_WelcomeMessage,
                //    WebContext.Current.User.UserName);
                this.WelcomeText.Text = WebContext.Current.User.UserName;
                this.LoginButton.Visibility = System.Windows.Visibility.Collapsed;
                this.LogoutButton.Visibility = System.Windows.Visibility.Visible;
                
                //ContentFrame.Refresh();
            }
            else
            {
                this.WelcomeText.Text = WindowStrings.LoginWindow_AuthenticatingMessage;
                this.LoginButton.Visibility = System.Windows.Visibility.Visible;
                this.LogoutButton.Visibility = System.Windows.Visibility.Collapsed;
                //ContentFrame.Refresh();
            }
            SystemMenuControl.RefreshSystemMenu();
        }

        //初始化QQ通信窗口
        public void InitializeQQListWindow()
        {
            //创建浮动窗口实例  
            IMFloatableControl fw = new IMFloatableControl();
            fw.ParentLayoutRoot = MainPageLayout;
            fw.Title = "QQ";
            fw.Width = _floatableWinWidth;
            fw.Height = _floatableWinHeight;
            //fw.ResizeMode = ResizeMode.CanResize;
            fw.Show();
            fw.Closed += (s, e) =>
                {
                    _isOpenQQWin = false;
                };
            _isOpenQQWin = true;
         
        }

        private void QQButton_Click(object sender, RoutedEventArgs e)
        {
            if (!_isOpenQQWin && (WebContext.Current.User.IsAuthenticated))
            {            
                InitializeQQListWindow();
            }
        }
    }
}
