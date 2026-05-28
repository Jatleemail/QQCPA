using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using SageLightApplication.Lib.Animation;
using SageLightApplication.Lib.Definitions;
using SageLightApplication.Assets.Resources;
using System.Collections.ObjectModel;

namespace SageLightApplication.Controls
{
    public partial class PopupMessage : UserControl 
    {
        //定义关闭窗口委托
        public delegate void CloseEventHandler(object sender, EventArgs e);
        public event CloseEventHandler CloseEvent;

        //定义一个timer用于定期查看有没有新消息
        private DispatcherTimer _anDTimer = new DispatcherTimer();

        //定义一个list存放现有未读消息
        private ObservableCollection<PopMessageText> _newMesssage = new ObservableCollection<PopMessageText>();

        //建立在listbox中显示类型标题的popmsgtext,以确定以后相应信息加入的位置
        private PopMessageText _systemMessage = new PopMessageText();
        private PopMessageText _msnMessage = new PopMessageText();
        private PopMessageText _poprojectMessage = new PopMessageText();


        //记录上次搜寻到的未读信息数
        private int _lastMessageC = new int();

        public PopupMessage()
        {
            InitializeComponent();


            this._anDTimer.Interval = new TimeSpan(0, 0, 0, 2, 0);

            this._anDTimer.Tick += new EventHandler(this.ScanMessage);

            this._anDTimer.Start();

            PopMessageText _tempmsgtext = new PopMessageText();

            _systemMessage.Caption = ControlStrings.PopMessage_SystemMessageCaption;
            _systemMessage.Uri = "消息类型";
            _newMesssage.Add(_systemMessage);

            _tempmsgtext = new PopMessageText();
            _tempmsgtext.Caption = "";
            _tempmsgtext.Uri = "消息类型";
            _newMesssage.Add(_tempmsgtext);


            _msnMessage.Caption = ControlStrings.PopMessage_MSNMessageCaption ;
            _msnMessage.Uri = "消息类型";
            _newMesssage.Add(_msnMessage);

            _tempmsgtext = new PopMessageText();
            _tempmsgtext.Caption = "";
            _tempmsgtext.Uri = "消息类型";
            _newMesssage.Add(_tempmsgtext);


            _poprojectMessage.Caption = ControlStrings.PopMessage_PoprojectMessageCaption ;
            _poprojectMessage.Uri = "消息类型";
            _newMesssage.Add(_poprojectMessage);

            _tempmsgtext = new PopMessageText();
            _tempmsgtext.Caption = "";
            _tempmsgtext.Uri = "消息类型";
            _newMesssage.Add(_tempmsgtext);

            _lastMessageC = _newMesssage.Count;

        }


        //从数据库读出未读信息添加到内存中
        public void AddMsg(PopMessageText item)
        {
            //判断相应信息应放位置
            int tempint = new int();
            if (item.MsgStyle == Constants.PopMessageStyle.System)
            {
                tempint = _newMesssage.IndexOf(_systemMessage);
            }
            else if (item.MsgStyle == Constants.PopMessageStyle.MSN)
            {
                tempint = _newMesssage.IndexOf(_msnMessage);
            }
            else
            {
                tempint = _newMesssage.IndexOf(_poprojectMessage);
            }

            _newMesssage.Insert(tempint + 2, item);
            
        }

        private void UserControl_Loaded(object sender, RoutedEventArgs e)
        {
            this.Visibility = Visibility.Collapsed;

            messageListBox.DataContext = _newMesssage;
            messageListBox.SelectedItem = 0;
            
        }

        //扫描信息变动
        private void ScanMessage(object s, EventArgs args)
        {
            if (_lastMessageC < _newMesssage.Count)
            {
                _lastMessageC = _newMesssage.Count;
                this.Show();
            }
        }

        /// <summary>
        /// 查看消息，删除未读信息
        /// </summary>
        private void ShowMessage(int msgIndex)
        {
            MessageBox.Show(_newMesssage[msgIndex].Text);
            _newMesssage.RemoveAt(msgIndex);
            _lastMessageC--;
        }


        #region 用来处理弹出控件的方式
        /// <summary>
        /// 弹出消息
        /// </summary>
        public void Show()
        {
            if (this.Visibility == Visibility.Collapsed )
            {
                UserControlMove Tmove = new UserControlMove();
                this.Visibility = Visibility.Visible;
                this.HorizontalAlignment = System.Windows.HorizontalAlignment.Right;
                this.VerticalAlignment = System.Windows.VerticalAlignment.Bottom;

                if (this.ActualHeight == 0)
                {
                    Tmove.MoveControl(this, new Thickness(0, 0, 10, -this.Height), new Thickness(0, 0, 10, 0), 2000);
                }
                else
                {
                    Tmove.MoveControl(this, new Thickness(0, 0, 10, -this.ActualHeight), new Thickness(0, 0, 10, 0), 2000);
                }

                this.Visibility = Visibility.Visible;
            }
        }

        /// <summary>
        /// 以动画效果弹出消息框
        /// </summary>
        /// <param name="BeginMargin">控件的起始位置</param>
        /// <param name="EndMargin">控件的结束位置</param>
        /// <param name="UseTime">移动所需时间 以毫秒为单位</param>
        public void Show(Thickness BeginMargin, Thickness EndMargin, long UseTime)
        {
            UserControlMove Tmove = new UserControlMove();
 
            Tmove.MoveControl(this, BeginMargin, EndMargin, UseTime);

            this.Visibility = Visibility.Visible;
        }

        /// <summary>
        /// 以动画效果弹出消息框
        /// </summary>
        /// <param name="BeginLeft">控件的起始位置x坐标</param>
        /// <param name="BeginTop">控件的起始位置y坐标</param>
        /// <param name="EndLeft">控件的结束位置x坐标</param>
        /// <param name="EndTop">控件的结束位置y坐标</param>
        /// <param name="UseTime">移动所需时间 以毫秒为单位</param>
        public void Show(double BeginLeft, double BeginTop, double EndLeft, double EndTop, long UseTime)
        {
            UserControlMove Tmove = new UserControlMove();
            Tmove.MoveControl(this, BeginLeft, BeginTop, EndLeft, EndTop, UseTime);
            this.Visibility = Visibility.Visible;
        }

        #endregion

        //当消息被点击了以后进行处理
        private void messageListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            ListBox tempListBox = (ListBox)sender;
            if (tempListBox.SelectedIndex != -1)
            {
                PopMessageText tempPopMsgText = (PopMessageText)tempListBox.Items[tempListBox.SelectedIndex];
                //如果点击的不是用来分隔消息类型的条目，则进行处理
                if (tempPopMsgText.Uri != "消息类型")
                {
                    ShowMessage(tempListBox.SelectedIndex);
                }
            }

        }
        

        private void closeButton_Click(object sender, RoutedEventArgs e)
        {
            this.Visibility = Visibility.Collapsed;
            if (CloseEvent != null)
            {
                CloseEvent(this, new EventArgs());
            }
        }
    }
    public class ttt
    {
    }

    /// <summary>
    /// 定义用来存储单条popmessage消息的类型
    /// </summary>
    public class PopMessageText
    {
        public Constants.PopMessageStyle MsgStyle { get; set; }

        public string Caption { get; set; }

        public string Text { get; set; }

        public string Uri { get; set; }

        public override string ToString()
        {
            return Caption;
        }

        public PopMessageText()
        {
            this.Caption = "消息";
            this.MsgStyle = Constants.PopMessageStyle.System;
            this.Text = "";
            this.Uri = "";
        }
    }

}
