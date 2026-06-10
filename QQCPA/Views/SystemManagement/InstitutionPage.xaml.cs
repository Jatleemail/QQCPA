using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace QQCPA.Views.SystemManagement;

public partial class InstitutionPage : UserControl
{
    private readonly SageLightDbContext _db = new();

    public InstitutionPage()
    {
        InitializeComponent();
    }

    private void Page_Loaded(object sender, RoutedEventArgs e)
    {
        LoadData();
    }

    private void LoadData()
    {
        var list = _db.SysInstitutions.AsNoTracking()
            .OrderBy(i => i.Sort)
            .ThenBy(i => i.Name)
            .ToList();
        gridControl.ItemsSource = list;
        DataCountText.Text = $"共 {list.Count} 个机构";
    }

    private void CreateButton_Click(object sender, RoutedEventArgs e)
    {
        var win = new InstitutionEditWindow();
        if (win.ShowDialog() == true) LoadData();
    }

    private void ModifyButton_Click(object sender, RoutedEventArgs e)
    {
        var sel = gridControl.GetFocusedRow() as SysInstitution;
        if (sel == null) { MessageBox.Show("请先选择一条记录", "提示"); return; }
        var win = new InstitutionEditWindow(sel);
        if (win.ShowDialog() == true) LoadData();
    }

    private void DeleteButton_Click(object sender, RoutedEventArgs e)
    {
        var sel = gridControl.GetFocusedRow() as SysInstitution;
        if (sel == null) { MessageBox.Show("请先选择一条记录", "提示"); return; }
        if (MessageBox.Show($"确认删除机构【{sel.Name}】?", "确认删除",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;
        var inst = _db.SysInstitutions.Find(sel.InstitutionId);
        if (inst != null) { _db.SysInstitutions.Remove(inst); _db.SaveChanges(); LoadData(); }
    }

    private void RefreshButton_Click(object sender, RoutedEventArgs e) => LoadData();

    private void gridControl_MouseDoubleClick(object sender, MouseButtonEventArgs e) => ModifyButton_Click(sender, e);
}
