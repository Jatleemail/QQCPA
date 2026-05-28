using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.KnowledgeManagement;

public partial class OverviewPage : UserControl
{
    public OverviewPage() { InitializeComponent(); }
    private void Show(UserControl p, string t) { new Window { Title = t, Content = p, Width = 1000, Height = 700, WindowStartupLocation = WindowStartupLocation.CenterScreen }.ShowDialog(); }
    private void BtnFile_Click(object s, RoutedEventArgs e) => Show(new FileManagementPage(), "文件管理");
    private void BtnSearch_Click(object s, RoutedEventArgs e) => Show(new FileSearchPage(), "文件搜索");
    private void BtnInfo_Click(object s, RoutedEventArgs e) => Show(new InfoPage(), "通知公告");
}
