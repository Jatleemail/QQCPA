using QQCPA.Data;
using System.Linq;
using System.Windows.Controls;

namespace QQCPA.Views.FinanceManagement;

public partial class ProFinanceDataSummaryPage : UserControl
{
    private readonly SageLightDbContext _db = new();
    public ProFinanceDataSummaryPage() { InitializeComponent(); LoadData(); }
    private void LoadData()
    {
        var summary = _db.ProjBaseInfos.Select(p => new
        {
            p.ProjectId,
            p.Name,
            p.ProjectNumber,
            p.BeginTime,
            p.CompleteTime,
            p.Status,
            receivableTotal = _db.ContractReceiveables.Where(r => r.ProjectId == p.ProjectId).Select(r => r.Amount ?? 0).ToList().DefaultIfEmpty(0).Sum(),
            payableTotal = _db.ContractPayables.Where(r => r.ProjectId == p.ProjectId).Select(r => r.Amount ?? 0).ToList().DefaultIfEmpty(0).Sum(),
            hasReceivedTotal = _db.FinaHasReceiveds.Where(r => r.ProjectId == p.ProjectId).Select(r => r.Amount ?? 0).ToList().DefaultIfEmpty(0).Sum(),
            hasPayableTotal = _db.FinaHasPayables.Where(r => r.ProjectId == p.ProjectId).Select(r => r.Amount ?? 0).ToList().DefaultIfEmpty(0).Sum(),
            invoiceTotal = _db.FinaInvoices.Where(i => _db.ContractReceiveables.Any(cr => cr.ContractId == i.ContractId && cr.ProjectId == p.ProjectId)).Select(i => i.Amount ?? 0).ToList().DefaultIfEmpty(0).Sum()
        }).ToList();

        gridControl.ItemsSource = summary;
    }
}
