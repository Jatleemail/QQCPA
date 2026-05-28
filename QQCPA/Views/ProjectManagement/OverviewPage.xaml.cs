using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.ProjectManagement;

public partial class OverviewPage : UserControl
{
    public OverviewPage() { InitializeComponent(); }
    private void Show(UserControl p, string t) { var w = new Window { Title = t, Content = p, Width = 1100, Height = 700, WindowStartupLocation = WindowStartupLocation.CenterScreen }; w.ShowDialog(); }
    private void BtnProjectList_Click(object s, RoutedEventArgs e) => Show(new ProjectListPage(), "项目列表");
    private void BtnMonitor_Click(object s, RoutedEventArgs e) => Show(new MonitorListPage(), "项目监控");
    private void BtnSchedule_Click(object s, RoutedEventArgs e) => Show(new StaffSchedulePage(), "人员安排");
    private void BtnService_Click(object s, RoutedEventArgs e) => Show(new ServiceProjectListPage(), "服务项目");
}
