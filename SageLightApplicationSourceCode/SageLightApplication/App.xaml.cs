using System;
using System.Windows;
using SageLightApplication.Views;
using System.ServiceModel.DomainServices.Client.ApplicationServices;
using SageLightApplication.Lib.Helper;
using SageLightApplication.Models;

namespace SageLightApplication
{
    public partial class App : Application
    {
        public App()
        {
            this.Startup += this.Application_Startup;
            this.Exit += this.Application_Exit;
            this.UnhandledException += this.Application_UnhandledException;
            InitializeComponent();

            // 创建 WebContext 并将其添加到 ApplicationLifetimeObjects 集合。
            // 这随后可以用作 WebContext.Current。
            WebContext webContext = new WebContext();
            webContext.Authentication = new FormsAuthentication();
            //webContext.Authentication = new WindowsAuthentication();
            this.ApplicationLifetimeObjects.Add(webContext);
        }

        private void Application_Startup(object sender, StartupEventArgs e)
        {
            //初始化文件参数
            new FileConfiguration(e.InitParams);

            // 这使您可以将 XAML 文件中的控件绑定到 WebContext.Current 属性。
            this.Resources.Add("WebContext", WebContext.Current);
            // 如果使用 Windows 身份验证，或如果用户在上次登录尝试时选择了“使我保持登录状态”，则会自动对用户进行身份验证。
            //WebContext.Current.Authentication.LoadUser(this.Application_UserLoaded, null);            
            this.RootVisual = new MainPage();
        }

        /// <summary>
        /// 在 <see cref="LoadUserOperation"/> 完成时调用。 
        /// 使用此事件处理程序可从您在 <see cref="InitializeRootVisual"/> 中创建的“加载 UI”切换为“应用程序 UI”。
        /// </summary>
        private void Application_UserLoaded(LoadUserOperation operation)
        {
            if (operation.HasError)
            {
                ErrorWindow.CreateNew(operation.Error);
                operation.MarkErrorAsHandled();
            }
        }

        private void Application_Exit(object sender, EventArgs e)
        {

        }

        private void Application_UnhandledException(object sender, ApplicationUnhandledExceptionEventArgs e)
        {
            // 如果应用程序是在调试器外运行的，则使用浏览器的
            // 异常机制报告该异常。在 IE 上，将在状态栏中用一个 
            // 黄色警报图标来显示该异常，而 Firefox 则会显示一个脚本错误。
            if (!System.Diagnostics.Debugger.IsAttached)
            {

                // 注意: 这使应用程序可以在已引发异常但尚未处理该异常的情况下
                // 继续运行。 
                // 对于生产应用程序，此错误处理应替换为向网站报告错误
                // 并停止应用程序。
                e.Handled = true;
                Deployment.Current.Dispatcher.BeginInvoke(delegate { ReportErrorToDOM(e); });
                ErrorWindow.CreateNew(e.ExceptionObject);
            }
        }

        private void ReportErrorToDOM(ApplicationUnhandledExceptionEventArgs e)
        {
            try
            {
                string errorMsg = e.ExceptionObject.Message + e.ExceptionObject.StackTrace;
                errorMsg = errorMsg.Replace('"', '\'').Replace("\r\n", @"\n");

                System.Windows.Browser.HtmlPage.Window.Eval("throw new Error(\"Unhandled Error in Silverlight Application " + errorMsg + "\");");
            }
            catch (Exception ex)
            {
                ErrorWindow.CreateNew(ex.Message);
            }
        }
    }
}
