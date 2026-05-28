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
using System.Threading;
using SageLightApplication.Web.Services;
using SageLightApplication.Lib.Helper;
using SageLightApplication.Views.ProjectManagement;
using SageLightApplication.Views.FinanceManagement;
using SageLightApplication.Models;


namespace SageLightApplication.Controls
{
    public partial class PopupMessageCtl : UserControl
    {
        public Frame PageFrame;
        private int _detailID;
        /// <summary>
        /// 编号
        /// </summary>
        public int DetailID
        {
            get { return _detailID; }
            set { _detailID = value; }
        }
        private string _messageTitle;
        /// <summary>
        /// 消息标题
        /// </summary>
        public string MessageTitle
        {
            get { return _messageTitle; }
            set
            {
                if (value.Length > 16)
                {
                    _messageTitle = value.Substring(0, 16) + "...";
                }
                else
                {
                    _messageTitle = value;
                }
            }
        }
        private string _messageContent;
        /// <summary>
        /// 消息内容【概括】
        /// </summary>
        public string MessageContent
        {
            get { return _messageContent; }
            set
            {
                if (!string.IsNullOrEmpty(value) && value.Length > 100)
                {
                    _messageContent = "    " + value.Substring(0, 100) + "...";
                }
                else
                {
                    _messageContent = "    " + value;
                }
            }
        }
        private string _uri;
        /// <summary>
        /// 链接地址
        /// </summary>
        public string Uri
        {
            get { return _uri; }
            set { _uri = value; }
        }
        public PopupMessageCtl()
        {
            InitializeComponent();
            this.Loaded += new RoutedEventHandler(PopupMessageCtl_Loaded);
        }

        void PopupMessageCtl_Loaded(object sender, RoutedEventArgs e)
        {
            messTitle.Text = MessageTitle;
            messContent.Text = MessageContent;
            storyPopUp.Begin();
            DownFunc();
        }
        public void DownFunc()
        {
            TimerCallback tmrCallBack=new TimerCallback(Down);
            Timer t = new Timer(tmrCallBack, null, AppConfigModel.Instance.PopUPDownTimeSpan, Timeout.Infinite);
        }
        public void Down(object obj)
        {
            this.Dispatcher.BeginInvoke((Action)delegate()
            {
                this.storyPopDown.Begin();
                this.storyPopDown.Completed += new EventHandler(storyPopDown_Completed);
            });
        }
        /// <summary>
        /// 向下滑动完成之后，将该消息窗体从父控件中移除
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private SystemDomainContext _sdc = new SystemDomainContext();
        void storyPopDown_Completed(object sender, EventArgs e)
        {
            Canvas homePageCanvas = this.Parent as Canvas;
            if (homePageCanvas != null)
            {
                homePageCanvas.Children.Remove(this);
            }
            //更新消息该接收人对此消息的状态
            _sdc.spSys_InformationDetailHandleProcedure(2, DetailID, "EDIT");
        }
        private void Border_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            Down(0);
        }

        private void linkView_Click(object sender, RoutedEventArgs e)
        {
            if (!string.IsNullOrEmpty(Uri))
            {
                if (Uri.IndexOf("MessageInfoPage.xaml") > 0)
                {
                    string strUri = string.Format(Uri + "&DetailID=" + DetailID);
                    System.Uri u = new System.Uri(strUri, UriKind.Relative);
                    PageFrame.Navigate(u);
                }
                else if ((Uri.IndexOf("ProjectInfoPage.xaml") > 0) || (Uri.IndexOf("ReportHistoryWindow.xaml") > 0))
                {
                    string[] paramStr = Uri.Split('&');
                    string module = DataConfigModel.Instance.ModuleIDByPage["ProjectInfoPage"];//paramStr[0].Remove(0, 49);
                    string name = paramStr[1].Remove(0, 5);
                    string path = paramStr[2].Remove(0, 5);
                    string allowOpen = paramStr[3].Remove(0, 5);
                    string projectid = paramStr[4].Remove(0, 10);
                    ProjectInfoWindow piw = new ProjectInfoWindow(module, name, path, false, int.Parse(projectid), 0,0,0,0);
                    piw.Show();
                }
                else if (Uri.IndexOf("InvoiceInfoPage.xaml") > 0)
                {
                    string[] paramStr = Uri.Split('&');
                    string module = paramStr[0].Remove(0, 49);
                    string name = paramStr[1].Remove(0, 5);
                    string path = paramStr[2].Remove(0, 5);
                    string allowOpen = paramStr[3].Remove(0, 5);
                    string invoiceid = paramStr[4].Remove(0, 10);
                    string contractid = paramStr[5].Remove(0, 11);
                    InvoiceInfoWindow iiw = new InvoiceInfoWindow(module, name, path, false, int.Parse(invoiceid), int.Parse(contractid));
                    iiw.Show();
                }
                else if (Uri.IndexOf("MessageBoard.xaml") >= 0)
                {
                    string[] paramStr = Uri.Split('&');
                    string module = paramStr[0].Remove(0, 21);
                    string number = paramStr[1].Remove(0, 5);
                    string allowOpen = paramStr[2].Remove(0, 5);
                    string projectID = paramStr[3].Remove(0, 10);
                    string name = paramStr[4].Remove(0, 12);
                    MessageBoard window = new MessageBoard();
                    window.Title = name;
                    window.ProjectNumber = number;
                    window.ModuleID = int.Parse(module);
                    window.ModuleItemID = int.Parse(projectID);
                    window.ProjectName = name;
                    window.Show();
                }
            }
            Down(0);
        }

    }
}
