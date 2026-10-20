using System.Linq;
using QQCPA.Data;

namespace QQCPA.Controls.Finance;

public partial class InvoiceTabControl : ContractFinanceTabBase
{
    public InvoiceTabControl() => InitializeComponent();

    public override void Load()
    {
        if (ContractId <= 0)
        {
            gridInvoice.ItemsSource = null;
            return;
        }

        using var db = new SageLightDbContext();
        gridInvoice.ItemsSource = db.FinaInvoices
            .Where(i => i.ContractId == ContractId)
            .OrderByDescending(i => i.CreateTime)
            .ToList();
    }
}
