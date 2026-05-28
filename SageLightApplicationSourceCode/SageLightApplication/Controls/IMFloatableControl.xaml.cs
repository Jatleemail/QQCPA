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
using SageLightApplication.Models;
using System.Windows.Browser;
using SageLightApplication.Lib.Helper;
using SageLightApplication.Web.Models;
using System.Collections.ObjectModel;

namespace SageLightApplication.Controls
{
    public partial class IMFloatableControl : FloatableWindow  
    {
        public IMFloatableControl()
        {
            InitializeComponent();
            InitializeData();
        }

        private void InitializeData()
        {
            ObservableCollection<Sys_User> userList = new ObservableCollection<Sys_User>(CommonDataModel.Instance.ActiveUser);
            ContentListBox.ItemsSource = userList;
            UserAutoCompleteBox.ItemsSource = userList;
        }

        #region 事件处理
        private void OKButton_Click(object sender, RoutedEventArgs e)  
        {  
            this.DialogResult = true;  
        } 
   
        private void CancelButton_Click(object sender, RoutedEventArgs e)  
        {  
            this.DialogResult = false;  
        }

        private void FloatableWindow_Loaded(object sender, RoutedEventArgs e)
        {

        }

        private void ContentListBox_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
        {
            if (ContentListBox.SelectedItem != null)
            {
                if ((ContentListBox.SelectedItem as Sys_User).QQ != null)
                {
                    string strUrl = string.Format(AppConfigModel.Instance.TencentQQURL, (ContentListBox.SelectedItem as Sys_User).QQ);
                    HtmlPage.Window.Eval("window.location.href='" + strUrl + "'");
                }
            }
        }

        private void UserAutoCompleteBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (UserAutoCompleteBox.SelectedItem != null)
            {
                if ((UserAutoCompleteBox.SelectedItem as Sys_User).QQ != null)
                {
                    string strUrl = string.Format(AppConfigModel.Instance.TencentQQURL, (UserAutoCompleteBox.SelectedItem as Sys_User).QQ);
                    HtmlPage.Window.Eval("window.location.href='" + strUrl + "'");
                }
            }
        }
        #endregion


    }
}
