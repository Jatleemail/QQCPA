using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.PersonalManagement;

public partial class OverviewPage : UserControl
{
    public OverviewPage() { InitializeComponent(); }
    private void Show(UserControl p, string t) { new Window { Title = t, Content = p, Width = 1000, Height = 700, WindowStartupLocation = WindowStartupLocation.CenterScreen }.ShowDialog(); }
    private void BtnProfile_Click(object s, RoutedEventArgs e) => Show(new ProfilePage(), "个人信息");
    private void BtnMessage_Click(object s, RoutedEventArgs e) => Show(new MessagePage(), "消息中心");
    private void BtnProject_Click(object s, RoutedEventArgs e) => Show(new MyProjectListPage(), "我的项目");
    private void BtnReport_Click(object s, RoutedEventArgs e) => Show(new MyReportListPage(), "我的报告");
    private void BtnSchedule_Click(object s, RoutedEventArgs e) => Show(new MySchedulePage(), "我的日程");
    private void BtnFile_Click(object s, RoutedEventArgs e) => Show(new MyFilePage(), "我的文件");
    private void BtnFinance_Click(object s, RoutedEventArgs e) => Show(new MyFinanceSummaryPage(), "我的财务");
}
