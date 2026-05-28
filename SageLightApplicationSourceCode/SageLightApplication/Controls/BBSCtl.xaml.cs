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
using SageLightApplication.Web.Services;

namespace SageLightApplication.Controls
{
    public partial class BBSCtl : UserControl
    {
        public string ThemeTitle { get; set; }/// <summary>
        /// 模块ＩＤ
        /// </summary>
        public int ModuleID { get; set; }
        /// <summary>
        /// 模块下每一项的ＩＤ
        /// </summary>
        public int ModuleItemID { get; set; }
        public string ProjectName { get; set; }
        public BBSCtl()
        {
            InitializeComponent();
        }
        private void UserControl_Loaded(object sender, RoutedEventArgs e)
        {
            LoadMessCount();
        }
        private SystemDomainContext _sdc = new SystemDomainContext();
        private void LoadMessCount()
        {
            _sdc.GetMessageBoardCount(ModuleID, ModuleItemID,lo=>{
                if (lo.IsComplete)
                {
                        itemCount.Text = lo.Value.ToString();
                }
            },null);
        }
        private void Image_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            MessageBoard window = new MessageBoard();
            window.Title = ThemeTitle;
            window.ModuleID = ModuleID;
            window.ModuleItemID = ModuleItemID;
            window.ProjectNumber = ThemeTitle;
            window.ProjectName = ProjectName;
            window.Count = int.Parse(itemCount.Text);
            window.Unloaded += window_Unloaded;
            window.Show();
        }

        void window_Unloaded(object sender, RoutedEventArgs e)
        {
            //刷新评论数
            LoadMessCount();
        }

    }
}
