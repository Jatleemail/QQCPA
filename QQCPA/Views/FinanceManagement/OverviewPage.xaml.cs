using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.FinanceManagement;

public partial class OverviewPage : UserControl
{
    public OverviewPage() { InitializeComponent(); }
    private void Show(UserControl p, string t) { new Window { Title = t, Content = p, Width = 1100, Height = 700, WindowStartupLocation = WindowStartupLocation.CenterScreen }.ShowDialog(); }
    private void BtnInvoice_Click(object s, RoutedEventArgs e) => Show(new InvoiceListPage(), "发票管理");
    private void BtnCollection_Click(object s, RoutedEventArgs e) => Show(new CollectionListPage(), "收款管理");
    private void BtnPayable_Click(object s, RoutedEventArgs e) => Show(new PayableListPage(), "付款管理");
    private void BtnRealCollection_Click(object s, RoutedEventArgs e) => Show(new RealCollectionListPage(), "实收管理");
    private void BtnRealPayable_Click(object s, RoutedEventArgs e) => Show(new RealPayableControl(), "实付管理");
    private void BtnHasPayable_Click(object s, RoutedEventArgs e) => Show(new HasPayablePage(), "应付记录");
    private void BtnHasReceived_Click(object s, RoutedEventArgs e) => Show(new HasReceivedPage(), "应收记录");
    private void BtnSummary_Click(object s, RoutedEventArgs e) => Show(new FinanceSummaryPage(), "财务汇总");
    private void BtnContractSummary_Click(object s, RoutedEventArgs e) => Show(new ContractFinanceDataSummaryPage(), "合同财务汇总");
    private void BtnProjSummary_Click(object s, RoutedEventArgs e) => Show(new ProFinanceDataSummaryPage(), "项目财务汇总");
}
