using QQCPA.Data;
using System.Linq;
using System.Windows.Controls;

namespace QQCPA.Views.FinanceManagement;

public partial class ContractFinanceDataSummaryPage : UserControl
{
    private readonly SageLightDbContext _db = new();
    public ContractFinanceDataSummaryPage() { InitializeComponent(); LoadData(); }
    private void LoadData()
    {
        var summary = _db.ContractBaseInfos.Select(c => new
        {
            c.ContractId,
            c.Name,
            c.ContractNumber,
            c.SignDate,
            c.BeginDate,
            c.EndDate,
            c.Customers,
            c.SalesName,
            receivableTotal = _db.ContractReceiveables.Where(r => r.ContractId == c.ContractId).Sum(r => r.Amount ?? 0),
            payableTotal = _db.ContractPayables.Where(p => p.ContractId == c.ContractId).Sum(p => p.Amount ?? 0),
            hasReceivedTotal = _db.FinaHasReceiveds.Where(r => r.ContractId == c.ContractId).Sum(r => r.Amount ?? 0),
            hasPayableTotal = _db.FinaHasPayables.Where(p => p.ContractId == c.ContractId).Sum(p => p.Amount ?? 0),
            invoiceTotal = _db.FinaInvoices.Where(i => i.ContractId == c.ContractId).Sum(i => i.Amount ?? 0),
            c.Status
        }).ToList();

        gridControl.ItemsSource = summary;
    }
}
