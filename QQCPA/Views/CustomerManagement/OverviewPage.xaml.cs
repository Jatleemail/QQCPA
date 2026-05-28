using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.CustomerManagement;

public partial class OverviewPage : UserControl
{
    public OverviewPage() { InitializeComponent(); }
    private void ShowPage(UserControl page, string title)
    {
        var w = new Window { Title = title, Content = page, Width = 1000, Height = 700, WindowStartupLocation = WindowStartupLocation.CenterScreen };
        w.ShowDialog();
    }
    private void BtnCustomer_Click(object s, RoutedEventArgs e) => ShowPage(new CustomerListPage(), "客户组织");
    private void BtnContract_Click(object s, RoutedEventArgs e) => ShowPage(new ContractListPage(), "合同管理");
    private void BtnChannel_Click(object s, RoutedEventArgs e) => ShowPage(new SalesChannelListPage(), "销售渠道");
    private void BtnContact_Click(object s, RoutedEventArgs e) => ShowPage(new ContactListPage(), "联系人管理");
    private void BtnServiceUnit_Click(object s, RoutedEventArgs e) => ShowPage(new ServiceUnitListPage(), "服务单位");
}
