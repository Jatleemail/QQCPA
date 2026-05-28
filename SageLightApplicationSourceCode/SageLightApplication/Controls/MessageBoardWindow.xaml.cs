using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace SageLightApplication.Controls
{
    public partial class MessageBoardWindow : ChildWindow
    {
        //public Source source { get; set; }
        private System.IO.FileInfo upFileinfo;
        /// <summary>
        /// 要上传文件信息
        /// </summary>
        public System.IO.FileInfo UpFileinfo
        {
            get { return upFileinfo; }
            set { upFileinfo = value; }
        }
        public MessageBoardWindow()
        {
            InitializeComponent();
            this.Loaded += MessageBoardWindow_Loaded;
        }

        void MessageBoardWindow_Loaded(object sender, RoutedEventArgs e)
        {//{
        //    ContentTextBox.DataContext = source;
        //    this.DataContext = this;
        }

        private void OKButton_Click(object sender, RoutedEventArgs e)
        {
            if (!string.IsNullOrEmpty(ContentTextBox.Xaml))
            {
                this.DialogResult = true;
            }
            else
            {
                MessageBox.Show("请填写你的评论！");
            }
        }
        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            this.DialogResult = false;
        }

        private void ContentTextBox_Loaded(object sender, RoutedEventArgs e)
        {
            if ((sender as RichTextBox).DataContext != null)
            {
                (sender as RichTextBox).Xaml = (sender as RichTextBox).DataContext.ToString();
            }
        }

        private void UpLoadFileBtn_Click(object sender, RoutedEventArgs e)
        {
            if (UpFileinfo != null)
            {
                MessageBoxResult result = MessageBox.Show("你要重新选择上传的文件么？", "提示", MessageBoxButton.OKCancel);
                if (result == MessageBoxResult.Cancel)
                {
                    return;
                }
            }
            OpenFileDialog openFileDialog = new OpenFileDialog()
            {  
                //弹出打开文件对话框要求用户自己选择在本地端打开的图片文件
                Filter = "Jpeg Files (*.jpg)|*.jpg|All Files(*.*)|*.*",
                Multiselect = false  //不允许多选 
            };
            if (openFileDialog.ShowDialog() == true)//.DialogResult.OK)
            {
                UpFileinfo = openFileDialog.File;
                if (UpFileinfo != null)
                {
                    WebClient webclient = new WebClient();
                    string uploadFileName = UpFileinfo.Name.ToString(); //获取所选文件的名字
                    FileTextBox.Text = uploadFileName;
                    //#region 把图片上传到服务器上

                    //Uri upTargetUri = new Uri(String.Format("http://localhost:4528/WebClientUpLoadStreamHandler.ashx?fileName={0}", uploadFileName), UriKind.Absolute); //指定上传地址

                    //webclient.OpenWriteCompleted += new OpenWriteCompletedEventHandler(webclient_OpenWriteCompleted);
                    //webclient.Headers["Content-Type"] = "multipart/form-data";

                    //webclient.OpenWriteAsync(upTargetUri, "POST", fileinfo.OpenRead());
                    //webclient.WriteStreamClosed += new WriteStreamClosedEventHandler(webclient_WriteStreamClosed);

                    //#endregion

                }
                else
                {
                    MessageBox.Show("请选取想要上载的图片!!!");
                }
            }

        }
    }
}

