using System.Windows;
using System.Globalization;
using System.Windows.Controls;
using System.Windows.Navigation;
using System.ServiceModel.DomainServices.Client.ApplicationServices;
using SageLightApplication.Views;
using SageLightApplication.Assets.Resources;
using SageLightApplication.Windows;
using SageLightApplication.Models;
using System;
using SageLightApplication.Lib.Helper;
using SageLightApplication.Controls;

namespace SageLightApplication
{
    public partial class MainPage : UserControl
    {
        public MainPage()
        {
            InitializeComponent();

            //初始化系统配置信息
            object obj = AppConfigModel.Instance;
            //初始化数据配置信息
            obj = DataConfigModel.Instance; 
            //初始化数据字典信息
            obj = DictionaryModel.Instance;
        }


        /// <summary>
        /// 如果导航成功，选中当前菜单
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void ContentFrame_Navigated(object sender, NavigationEventArgs e)
        {
            foreach (UIElement child in LinkPanel.Children)
            {
                HyperlinkButton hb = child as HyperlinkButton;
                if (hb != null && hb.NavigateUri != null)
                {
                    if (hb.NavigateUri.ToString().Equals(e.Uri.ToString()))
                    {
                        VisualStateManager.GoToState(hb, "Focused", true);
                    }
                    else
                    {
                        VisualStateManager.GoToState(hb, "Unfocused", true);
                    }
                }
            }
        }

        /// <summary>
        /// 如果导航过程中出现错误，则显示错误窗口
        /// </summary>
        private void ContentFrame_NavigationFailed(object sender, NavigationFailedEventArgs e)
        {
            e.Handled = true;
            ErrorWindow.CreateNew(e.Exception);
        }
    }
}
