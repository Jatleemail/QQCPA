using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.PersonnelManagement;

public partial class OverviewPage : UserControl
{
    public OverviewPage() { InitializeComponent(); }
    private void Show(UserControl p, string t) { new Window { Title = t, Content = p, Width = 1000, Height = 700, WindowStartupLocation = WindowStartupLocation.CenterScreen }.ShowDialog(); }
    private void BtnEmployee_Click(object s, RoutedEventArgs e) => Show(new PersonnelListPage(), "员工管理");
    private void BtnPerformance_Click(object s, RoutedEventArgs e) => Show(new PerformanceListPage(), "绩效报告");
    private void BtnDailyReport_Click(object s, RoutedEventArgs e) => Show(new ReportListPage(), "日报管理");
    private void BtnInfo_Click(object s, RoutedEventArgs e) => Show(new InfoListPage(), "信息公告");
}
