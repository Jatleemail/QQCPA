using DevExpress.Xpf.Bars;
using QQCPA.Data;
using System.Linq;
using System.Windows.Controls;

namespace QQCPA.Views.FinanceManagement;

public partial class RealPayableControl : UserControl
{
    private readonly SageLightDbContext _db = new();
    public RealPayableControl() { InitializeComponent(); LoadData(); }
    private void LoadData() => gridControl.ItemsSource = _db.FinaRealPayables.OrderByDescending(p => p.CreateTime).ToList();
    private void BtnRefresh_Click(object s, ItemClickEventArgs e) => LoadData();
}
