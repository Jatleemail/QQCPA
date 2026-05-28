using DevExpress.Xpf.Bars;
using QQCPA.Data;
using System.Linq;
using System.Windows.Controls;

namespace QQCPA.Views.FinanceManagement;

public partial class FinanceSummaryPage : UserControl
{
    private readonly SageLightDbContext _db = new();
    public FinanceSummaryPage() { InitializeComponent(); LoadData(); }
    private void LoadData()
    {
        var totalCollection = _db.FinaRealCollections.Sum(r => r.Amount ?? 0);
        var totalPayable = _db.FinaRealPayables.Sum(p => p.Amount ?? 0);
        var totalInvoice = _db.FinaInvoices.Sum(i => i.Amount ?? 0);
        var collectionCount = _db.FinaRealCollections.Count();
        var payableCount = _db.FinaRealPayables.Count();
        var invoiceCount = _db.FinaInvoices.Count();

        gridControl.ItemsSource = new[]
        {
            new { Item = "实收总额", Amount = totalCollection, Count = collectionCount },
            new { Item = "实付总额", Amount = totalPayable, Count = payableCount },
            new { Item = "发票总额", Amount = totalInvoice, Count = invoiceCount },
        }.ToList();
    }
    private void BtnRefresh_Click(object s, ItemClickEventArgs e) => LoadData();
}
