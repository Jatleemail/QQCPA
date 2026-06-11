using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.FinanceManagement;

public partial class OverviewPage : UserControl
{
    public OverviewPage() { InitializeComponent(); }

    private void Show(UserControl p, string t)
    {
        new Window
        {
            Title = t, Content = p,
            Width = 1200, Height = 750,
            WindowStartupLocation = WindowStartupLocation.CenterScreen
        }.ShowDialog();
    }

    private void BtnInvoice_Click(object s, RoutedEventArgs e) => Show(new InvoiceListPage(), "发票管理");
    private void BtnContractSummary_Click(object s, RoutedEventArgs e) => Show(new FinanceSummaryPage(), "财务汇总");
    private void BtnProjSummary_Click(object s, RoutedEventArgs e) => Show(new ProFinanceDataSummaryPage(), "项目财务汇总");
    private void BtnRealCollection_Click(object s, RoutedEventArgs e) => Show(new RealCollectionListPage(), "实收管理");
    private void BtnHasReceived_Click(object s, RoutedEventArgs e) => Show(new HasReceivedPage(), "已收记录");
    private void BtnRealPayable_Click(object s, RoutedEventArgs e) => Show(new PayableListPage(), "实付管理");
    private void BtnHasPayable_Click(object s, RoutedEventArgs e) => Show(new HasPayablePage(), "已付记录");
}
