using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using SageLightApplication.Lib.Helper;
using SageLightApplication.Lib.Definitions;

namespace SageLightApplication.Controls
{
    public partial class SearchToolbar : UserControl
    {
        public delegate void ToolbarClick(object sender, ToolbarEventArgs e);
        public event ToolbarClick ToolbarAction;

        public SearchToolbar()
        {
            InitializeComponent();
        }

        private void UserControl_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && this.SearchButton.IsEnabled)
            {
                if (ToolbarAction != null)
                    ToolbarAction(sender, new ToolbarEventArgs(Constants.ToolbarAction.Search, SearchText.Text.Trim()));
            }
        }

        private void SearchButton_Click(object sender, RoutedEventArgs e)
        {
            if (ToolbarAction != null)
                ToolbarAction(sender, new ToolbarEventArgs(Constants.ToolbarAction.Search, SearchText.Text.Trim()));
        }
    }
}
