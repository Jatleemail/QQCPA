using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace QQCPA.Views.SystemManagement;

public partial class OtherPage : UserControl
{
    private readonly SageLightDbContext _db = new();
    private List<RefViewModel> _all = new();

    public OtherPage()
    {
        InitializeComponent();
    }

    private void Page_Loaded(object sender, RoutedEventArgs e)
    {
        LoadData();
    }

    private void LoadData()
    {
        var refs = _db.SysReferenceNumbers.AsNoTracking().OrderBy(r => r.ReferenceId).ToList();
        var nameMap = refs.ToDictionary(r => r.ReferenceId, r => r.Name);
        _all = refs.Select(r => new RefViewModel
        {
            ReferenceId = r.ReferenceId,
            Name = r.Name,
            ShortName = r.ShortName,
            ParentId = r.ParentId,
            ParentName = r.ParentId.HasValue && nameMap.TryGetValue(r.ParentId.Value, out var p) ? p : "",
            Description = r.Description,
            CreateTime = r.CreateTime
        }).ToList();
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        IEnumerable<RefViewModel> q = _all;
        var kw = TxtSearch.Text?.Trim();
        if (!string.IsNullOrEmpty(kw))
            q = q.Where(r => (r.Name ?? "").Contains(kw, StringComparison.OrdinalIgnoreCase) ||
                              (r.ShortName ?? "").Contains(kw, StringComparison.OrdinalIgnoreCase));
        var list = q.ToList();
        gridControl.ItemsSource = list;
        DataCountText.Text = $"共 {list.Count} 条";
    }

    private void TxtSearch_EditValueChanged(object sender, DevExpress.Xpf.Editors.EditValueChangedEventArgs e) => ApplyFilter();

    private void CreateButton_Click(object sender, RoutedEventArgs e)
    {
        var win = new ReferenceNumberEditWindow();
        if (win.ShowDialog() == true) LoadData();
    }

    private void ModifyButton_Click(object sender, RoutedEventArgs e)
    {
        var sel = gridControl.GetFocusedRow() as RefViewModel;
        if (sel == null) { MessageBox.Show("请先选择一条记录", "提示"); return; }
        var refNum = _db.SysReferenceNumbers.AsNoTracking().FirstOrDefault(r => r.ReferenceId == sel.ReferenceId);
        if (refNum == null) return;
        var win = new ReferenceNumberEditWindow(refNum);
        if (win.ShowDialog() == true) LoadData();
    }

    private void DeleteButton_Click(object sender, RoutedEventArgs e)
    {
        var sel = gridControl.GetFocusedRow() as RefViewModel;
        if (sel == null) { MessageBox.Show("请先选择一条记录", "提示"); return; }
        if (MessageBox.Show($"确认删除文号【{sel.Name}】?", "确认删除",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;
        var rn = _db.SysReferenceNumbers.Find(sel.ReferenceId);
        if (rn != null) { _db.SysReferenceNumbers.Remove(rn); _db.SaveChanges(); LoadData(); }
    }

    private void RefreshButton_Click(object sender, RoutedEventArgs e) => LoadData();

    private void gridControl_MouseDoubleClick(object sender, MouseButtonEventArgs e) => ModifyButton_Click(sender, e);

    public sealed class RefViewModel
    {
        public short ReferenceId { get; set; }
        public string Name { get; set; }
        public string ShortName { get; set; }
        public short? ParentId { get; set; }
        public string ParentName { get; set; }
        public string Description { get; set; }
        public DateTime? CreateTime { get; set; }
    }
}
