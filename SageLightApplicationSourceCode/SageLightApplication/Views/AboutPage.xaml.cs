using System.Windows.Controls;
using System.Windows.Navigation;
using SageLightApplication.Assets.Resources;
using SageLightApplication.Lib.Helper;
using System.Windows;
using System;
using SageLightApplication.Helpers;
using SageLightApplication.Models;
using System.Collections.ObjectModel;
using SageLightApplication.Lib.Definitions;
using SageLightApplication.Views.ProjectManagement;
using SageLightApplication.Web.Models;



namespace SageLightApplication.Views
{
    public partial class AboutPage : Page
    {
        public ObservableCollection<spGetNodeInfoByTransationGUID_Result> _workFlow = new ObservableCollection<spGetNodeInfoByTransationGUID_Result>();
    
        public AboutPage()
        {
            InitializeComponent();
            this.Title = PageStrings.AboutPage_Title;
            //myToolbar.ToolbarAction +=new Controls.Toolbar.ToolbarClick(myToolbar_ToolbarAction);
            //projectFlow1.ItemsSource = _workFlow;
          
        }

//        // 当用户导航到此页面时执行。
//        protected override void OnNavigatedTo(NavigationEventArgs e)
//        {
//        }

//        private void button1_Click(object sender, RoutedEventArgs e)
//        {
//            System.Random rd = new System.Random(System.DateTime.Now.Millisecond);
//            spGetNodeInfoByTransationGUID_Result temppfi = new spGetNodeInfoByTransationGUID_Result();
//            temppfi.NodeID = 1;
//            //temppfi.Number = 1;
//            temppfi.CompleteTime = DateTime.Now;
//            if (rd.Next(0, 2) == 0)
//            {
//                temppfi.isCurrentDeal = true;
//            }
//            else
//            {
//                temppfi.isCurrentDeal = false;
//            }
//            _workFlow.Add(temppfi);
//            //projectFlow1.TransationGUID = "6059F3B3-CA97-4B00-96F4-B14357D7F020";
//        }

//        private void button2_Click(object sender, RoutedEventArgs e)
//        {
//            _workFlow[0].NodeID = 2;
//            _workFlow[0].isCurrentDeal = false;
//        }

//        private void projectFlow1_SelectionChanged(object sender, SelectionChangedEventArgs e)
//        {
//            ProjectFlowControl templb = (ProjectFlowControl)sender;
//            MessageBox.Show(templb.SelectedIndex.ToString());
//        }

//        private void button3_Click(object sender, RoutedEventArgs e)
//        {


//            try
//            {
//                this.webBrowser1.Navigate(new Uri("http://localhost/SageLightApplication.Web/SayHi.htm", UriKind.Absolute));
//                //webBrowser1.LoadCompleted += new LoadCompletedEventHandler(webBrowser1_LoadCompleted);

//            }
//            catch (Exception)
//            {

//                MessageBox.Show("对不起网路繁忙，请稍候再试","温馨提示",MessageBoxButton.OK);
//                return;
//            }
//        }

//        void webBrowser1_LoadCompleted(object sender, NavigationEventArgs e)
//        {
           
//        }
////点击创建项目，调用WebService
       
//        private void button4_Click(object sender, RoutedEventArgs e)
//        {
//          //  AddFroumService.CreateNewForumRequest s = new AddFroumService.CreateNewForumRequest();
 
//        }

    }
}
