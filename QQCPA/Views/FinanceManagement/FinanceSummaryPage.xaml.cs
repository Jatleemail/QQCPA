using DevExpress.Xpf.Bars;
using System.Windows.Controls;

namespace QQCPA.Views.FinanceManagement;

public partial class FinanceSummaryPage : UserControl
{
    public FinanceSummaryPage()
    {
        InitializeComponent();
        // 数据加载交给各子页自己的 Loaded：默认选中的「项目财务总表」立即加载，
        // 「合同财务总表」首次切到该 tab 时才加载，避免打开页面就白跑一次重查询。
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
