using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SageLightApplication.Lib.Helper;
using SageLightApplication.Lib.Definitions;

namespace SageLightApplication.Controls
{
    public partial class Toolbar : UserControl
    {
        public delegate void ToolbarClick(object sender, ToolbarEventArgs e);
        public event ToolbarClick ToolbarAction;

        public Toolbar()
        {
            InitializeComponent();
        }

        /// <summary>
        /// 显示所有按钮
        /// </summary>
        public void VisibleAllButton()
        {
            CreateButton.Visibility = System.Windows.Visibility.Visible;
            ModifyButton.Visibility = System.Windows.Visibility.Visible;
            SaveButton.Visibility = System.Windows.Visibility.Visible;
            CancelButton.Visibility = System.Windows.Visibility.Visible;
            DeleteButton.Visibility = System.Windows.Visibility.Visible;
            RefreshButton.Visibility = System.Windows.Visibility.Visible;
            PrintButton.Visibility = System.Windows.Visibility.Visible;
            ExportButton.Visibility = System.Windows.Visibility.Visible;
            BackButton.Visibility = System.Windows.Visibility.Visible;
            StartButton.Visibility = System.Windows.Visibility.Visible;
            GotoButton.Visibility = System.Windows.Visibility.Visible;
            BBSButton.Visibility = System.Windows.Visibility.Visible;
        }

        /// <summary>
        /// 隐藏所有按钮
        /// </summary>
        public void CollapsedAllButton()
        {            
            CreateButton.Visibility = System.Windows.Visibility.Collapsed;
            ModifyButton.Visibility = System.Windows.Visibility.Collapsed;
            SaveButton.Visibility = System.Windows.Visibility.Collapsed;
            CancelButton.Visibility = System.Windows.Visibility.Collapsed;
            DeleteButton.Visibility = System.Windows.Visibility.Collapsed;
            RefreshButton.Visibility = System.Windows.Visibility.Collapsed;
            PrintButton.Visibility = System.Windows.Visibility.Collapsed;
            ExportButton.Visibility = System.Windows.Visibility.Collapsed;
            BackButton.Visibility = System.Windows.Visibility.Collapsed;
            StartButton.Visibility = System.Windows.Visibility.Collapsed;
            GotoButton.Visibility = System.Windows.Visibility.Collapsed;
            BBSButton.Visibility = System.Windows.Visibility.Collapsed;
        }

        /// <summary>
        /// 开启所有按钮，使点击有效
        /// </summary>
        public void EnableAllButton()
        {
            CreateButton.IsEnabled = true;
            ModifyButton.IsEnabled = true;
            SaveButton.IsEnabled = true;
            CancelButton.IsEnabled = true;
            DeleteButton.IsEnabled = true;
            RefreshButton.IsEnabled = true;
            PrintButton.IsEnabled = true;
            ExportButton.IsEnabled = true;
            BackButton.IsEnabled = true;
            StartButton.IsEnabled = true;
            GotoButton.IsEnabled = true;
            BBSButton.IsEnabled = true;
        }

        /// <summary>
        /// 禁用所有按钮，使点击无效
        /// </summary>
        public void DisableAllButton()
        {
            CreateButton.IsEnabled=false;
            ModifyButton.IsEnabled = false;
            SaveButton.IsEnabled = false;
            CancelButton.IsEnabled = false;
            DeleteButton.IsEnabled = false;
            RefreshButton.IsEnabled = false;
            PrintButton.IsEnabled = false;
            ExportButton.IsEnabled = false;
            BackButton.IsEnabled = false;
            StartButton.IsEnabled = false;
            GotoButton.IsEnabled = false;
            BBSButton.IsEnabled = false;
        }

        #region Event Methods
        private void CreateButton_Click(object sender, RoutedEventArgs e)
        {
            if (ToolbarAction != null)
                ToolbarAction(sender, new ToolbarEventArgs(Constants.ToolbarAction.Create, string.Empty));
        }

        private void ModifyButton_Click(object sender, RoutedEventArgs e)
        {
            if (ToolbarAction != null)
                ToolbarAction(sender, new ToolbarEventArgs(Constants.ToolbarAction.Modify, string.Empty));
        }

        private void SaveButton_Click(object sender, RoutedEventArgs e)
        {
            if (ToolbarAction != null)
                ToolbarAction(sender, new ToolbarEventArgs(Constants.ToolbarAction.Save, string.Empty));
        }

        private void DeleteButton_Click(object sender, RoutedEventArgs e)
        {
            if (ToolbarAction != null)
                ToolbarAction(sender, new ToolbarEventArgs(Constants.ToolbarAction.Delete, string.Empty));
        }        

        private void RefreshButton_Click(object sender, RoutedEventArgs e)
        {
            if (ToolbarAction != null)
                ToolbarAction(sender, new ToolbarEventArgs(Constants.ToolbarAction.Refresh, string.Empty));
        }

        private void PrintButton_Click(object sender, RoutedEventArgs e)
        {
            if (ToolbarAction != null)
                ToolbarAction(sender, new ToolbarEventArgs(Constants.ToolbarAction.Print, string.Empty));
        }

        private void BackButton_Click(object sender, RoutedEventArgs e)
        {
            if (ToolbarAction != null)
                ToolbarAction(sender, new ToolbarEventArgs(Constants.ToolbarAction.Back, string.Empty));
        }

        private void ExportButton_Click(object sender, RoutedEventArgs e)
        {
            if (ToolbarAction != null)
                ToolbarAction(sender, new ToolbarEventArgs(Constants.ToolbarAction.Export, string.Empty));
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            if (ToolbarAction != null)
                ToolbarAction(sender, new ToolbarEventArgs(Constants.ToolbarAction.Cancel, string.Empty));
        }

        private void GotoButton_Click(object sender, RoutedEventArgs e)
        {
            if (ToolbarAction != null)
                ToolbarAction(sender, new ToolbarEventArgs(Constants.ToolbarAction.Goto, string.Empty));
        }

        private void StartButton_Click(object sender, RoutedEventArgs e)
        {
            if (ToolbarAction != null)
                ToolbarAction(sender, new ToolbarEventArgs(Constants.ToolbarAction.Start, string.Empty));
        }

        private void BBSButton_Click(object sender, RoutedEventArgs e)
        {
            if (ToolbarAction != null)
                ToolbarAction(sender, new ToolbarEventArgs(Constants.ToolbarAction.BBS, string.Empty));
        }
        #endregion
    }
}
