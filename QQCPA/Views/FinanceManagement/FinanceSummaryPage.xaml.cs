using DevExpress.Xpf.Bars;
using System.Windows.Controls;

namespace QQCPA.Views.FinanceManagement;

public partial class FinanceSummaryPage : UserControl
{
    public FinanceSummaryPage()
    {
        InitializeComponent();
        Loaded += (s, e) => contractPage.LoadData();
    }

    private void BtnRefresh_Click(object s, ItemClickEventArgs e)
    {
        if (tabContract.IsSelected)
            contractPage.LoadData();
        else
            projectPage.LoadData();
    }

    private void BtnExport_Click(object s, ItemClickEventArgs e)
    {
        if (tabContract.IsSelected)
            contractPage.ExportToExcel();
        else
            projectPage.ExportToExcel();
    }
}
