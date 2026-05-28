using DevExpress.Xpf.Bars;
using QQCPA.Data;
using QQCPA.Models;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.SystemManagement;

public partial class OtherPage : UserControl
{
    private readonly SageLightDbContext _db = new();

    public OtherPage()
    {
        InitializeComponent();
        LoadData();
    }

    private void LoadData()
    {
        gridControl.ItemsSource = _db.SysReferenceNumbers
            .OrderBy(r => r.ReferenceId)
            .ToList();
    }

    private void BtnAdd_ItemClick(object sender, ItemClickEventArgs e)
    {
        var win = new ReferenceNumberEditWindow();
        if (win.ShowDialog() == true) LoadData();
    }

    private void BtnEdit_ItemClick(object sender, ItemClickEventArgs e)
    {
        var sel = gridControl.GetFocusedRow() as SysReferenceNumber;
        if (sel == null) return;
        var win = new ReferenceNumberEditWindow(sel);
        if (win.ShowDialog() == true) LoadData();
    }

    private void BtnDelete_ItemClick(object sender, ItemClickEventArgs e)
    {
        var sel = gridControl.GetFocusedRow() as SysReferenceNumber;
        if (sel == null) return;
        if (MessageBox.Show("确认删除吗?", "确认", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
        {
            var rn = _db.SysReferenceNumbers.Find(sel.ReferenceId);
            if (rn != null) { _db.SysReferenceNumbers.Remove(rn); _db.SaveChanges(); LoadData(); }
        }
    }

    private void BtnRefresh_ItemClick(object sender, ItemClickEventArgs e) => LoadData();

    private void TableView_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        BtnEdit_ItemClick(sender, null!);
    }
}
