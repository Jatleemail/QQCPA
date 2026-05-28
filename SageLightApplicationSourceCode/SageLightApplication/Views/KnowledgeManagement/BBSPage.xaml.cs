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
using System.Text;
using SageLightApplication.Lib.Helper;
using System.Windows.Browser;

namespace SageLightApplication.Views.KnowledgeManagement
{
    public partial class BBSPage : Page
    {
        public BBSPage()
        {
            InitializeComponent();
        }

        // Executes when the user navigates to this page.
        protected override void OnNavigatedTo(NavigationEventArgs e)
        {

        }

        private void Button_Click(object sender, RoutedEventArgs e)
        {
                StringBuilder jsStr = new StringBuilder();
                jsStr.Append("showModalDialog('");
                jsStr.AppendFormat(AppConfigModel.Instance.CompanyBBSURL, (sender as Button).Tag);
                jsStr.Append("',");
                jsStr.Append("'BBS',");
                jsStr.Append("'dialogWidth:640px;dialogHeight:480px;center:yes;help:no;resizable:no;status:no')");
                HtmlPage.Window.Eval(jsStr.ToString());
            }
        }

    }
