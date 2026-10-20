using System.Linq;
using QQCPA.Data;

namespace QQCPA.Controls.Finance;

public partial class HasPayableTabControl : ContractFinanceTabBase
{
    public HasPayableTabControl() => InitializeComponent();

    public override void Load()
    {
        if (ContractId <= 0)
        {
            gridHasPayable.ItemsSource = null;
            return;
        }

        using var db = new SageLightDbContext();
        gridHasPayable.ItemsSource = db.FinaHasPayables
            .Where(h => h.ContractId == ContractId)
            .OrderByDescending(h => h.CreateTime)
            .ToList();
    }
}
