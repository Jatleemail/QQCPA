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
using SageLightApplication.Assets.Resources;

namespace SageLightApplication.Views
{
    public partial class HelpPage : Page
    {
        public HelpPage()
        {
            InitializeComponent();
            this.Title = PageStrings.HelpPage_Title;
        }

        // 当用户导航到此页面时执行。
        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            //if (!WebContext.Current.User.IsAuthenticated)
            //{//未经验证用户身份
            //    //Todo:将替换成提示页面
            //    this.NavigationService.Navigate(new Uri("/DefaultPage", UriKind.Relative));
            //}
        }
    }
}
