using DevExpress.Xpf.Bars;
using QQCPA.Data;
using QQCPA.Models;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.SystemManagement;

public partial class WorkflowPage : UserControl
{
    private readonly SageLightDbContext _db = new();

    public WorkflowPage()
    {
        InitializeComponent();
        LoadData();
    }

    private void LoadData()
    {
        gridControl.ItemsSource = _db.FlowFormTypes
            .OrderBy(f => f.FormTypeName)
            .ToList();
    }

    private void BtnAdd_ItemClick(object sender, ItemClickEventArgs e)
    {
        var win = new WorkFlowFormTypeEditWindow();
        if (win.ShowDialog() == true) LoadData();
    }

    private void BtnEdit_ItemClick(object sender, ItemClickEventArgs e)
    {
        var sel = gridControl.GetFocusedRow() as FlowFormType;
        if (sel == null) return;
        var win = new WorkFlowFormTypeEditWindow(sel);
        if (win.ShowDialog() == true) LoadData();
    }

    private void BtnDelete_ItemClick(object sender, ItemClickEventArgs e)
    {
        var sel = gridControl.GetFocusedRow() as FlowFormType;
        if (sel == null) return;
        if (MessageBox.Show($"确认删除流程模板 {sel.FormTypeName}?", "确认", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
        {
            var ft = _db.FlowFormTypes.Find(sel.FormTypeId);
            if (ft != null) { _db.FlowFormTypes.Remove(ft); _db.SaveChanges(); LoadData(); }
        }
    }

    private void BtnViewFlow_ItemClick(object sender, ItemClickEventArgs e)
    {
        var sel = gridControl.GetFocusedRow() as FlowFormType;
        if (sel == null) return;

        var flows = _db.FlowBaseInfos
            .Where(f => f.FormTypeId == sel.FormTypeId)
            .OrderByDescending(f => f.CreateTime)
            .ToList();

        var itemsSource = flows.Select(f => new
        {
            f.FlowId,
            f.FlowName,
            f.Version,
            f.Flag,
            f.Description,
            f.CreateTime
        }).ToList();

        var grid = new DevExpress.Xpf.Grid.GridControl { ItemsSource = itemsSource };
        grid.View = new DevExpress.Xpf.Grid.TableView { ShowAutoFilterRow = true };

        new Window
        {
            Title = $"流程实例 - {sel.FormTypeName}",
            Content = grid,
            Width = 800,
            Height = 500,
            WindowStartupLocation = WindowStartupLocation.CenterScreen
        }.ShowDialog();
    }

    private void BtnNodes_ItemClick(object sender, ItemClickEventArgs e)
    {
        var sel = gridControl.GetFocusedRow() as FlowFormType;
        if (sel == null) return;
        var win = new WorkFlowNodePage(sel.FormTypeId, sel.FormTypeName);
        win.ShowDialog();
    }

    private void BtnRefresh_ItemClick(object sender, ItemClickEventArgs e) => LoadData();

    private void TableView_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        var sel = gridControl.GetFocusedRow() as FlowFormType;
        if (sel == null) return;
        var win = new WorkFlowFormTypeEditWindow(sel);
        if (win.ShowDialog() == true) LoadData();
    }
}
