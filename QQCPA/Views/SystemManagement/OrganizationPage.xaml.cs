using DevExpress.Xpf.Grid;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace QQCPA.Views.SystemManagement;

public partial class OrganizationPage : UserControl
{
    private readonly SageLightDbContext _db = new();

    public OrganizationPage()
    {
        InitializeComponent();
    }

    private void Page_Loaded(object sender, RoutedEventArgs e)
    {
        LoadData();
    }

    private void LoadData()
    {
        var orgs = _db.SysOrganizations.AsNoTracking()
            .OrderBy(o => o.Sort).ThenBy(o => o.Name).ToList();
        var instMap = _db.SysInstitutions.AsNoTracking()
            .ToDictionary(i => i.InstitutionId, i => i.Name);

        var validIds = new HashSet<string>(orgs.Select(o => o.OrganizationId));
        var rows = orgs.Select(o => new OrgViewModel
        {
            OrganizationId = o.OrganizationId,
            ParentOrganizationId = (string.IsNullOrEmpty(o.ParentOrganizationId) ||
                                    !validIds.Contains(o.ParentOrganizationId)) ? null : o.ParentOrganizationId,
            Name = o.Name,
            ShortName = o.ShortName,
            Type = o.Type,
            Leader = o.Leader,
            ConnetPerson = o.ConnetPerson,
            Phone = o.Phone,
            Sort = o.Sort,
            InstitutionId = o.InstitutionId,
            InstitutionName = (o.InstitutionId.HasValue && instMap.TryGetValue(o.InstitutionId.Value, out var n)) ? n : ""
        }).ToList();

        treeListControl.ItemsSource = rows;
        DataCountText.Text = $"共 {rows.Count} 个部门";
    }

    private OrgViewModel GetSelected()
    {
        if (treeListControl.SelectedItem is OrgViewModel s) return s;
        return treeListView.FocusedNode?.Content as OrgViewModel;
    }

    private void CreateButton_Click(object sender, RoutedEventArgs e)
    {
        var win = new OrganizationEditWindow();
        if (win.ShowDialog() == true) LoadData();
    }

    private void AddChildButton_Click(object sender, RoutedEventArgs e)
    {
        var sel = GetSelected();
        if (sel == null) { MessageBox.Show("请先选择父部门", "提示"); return; }
        var win = new OrganizationEditWindow(parentId: sel.OrganizationId);
        if (win.ShowDialog() == true) LoadData();
    }

    private void ModifyButton_Click(object sender, RoutedEventArgs e)
    {
        var sel = GetSelected();
        if (sel == null) { MessageBox.Show("请先选择一个部门", "提示"); return; }
        var org = _db.SysOrganizations.AsNoTracking().FirstOrDefault(o => o.OrganizationId == sel.OrganizationId);
        if (org == null) return;
        var win = new OrganizationEditWindow(org);
        if (win.ShowDialog() == true) LoadData();
    }

    private void DeleteButton_Click(object sender, RoutedEventArgs e)
    {
        var sel = GetSelected();
        if (sel == null) { MessageBox.Show("请先选择一个部门", "提示"); return; }
        var hasChildren = _db.SysOrganizations.Any(o => o.ParentOrganizationId == sel.OrganizationId);
        if (hasChildren)
        {
            MessageBox.Show("该部门存在下级部门，请先删除下级", "无法删除", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (MessageBox.Show($"确认删除部门【{sel.Name}】?", "确认删除",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;
        var org = _db.SysOrganizations.Find(sel.OrganizationId);
        if (org != null) { _db.SysOrganizations.Remove(org); _db.SaveChanges(); LoadData(); }
    }

    private void RefreshButton_Click(object sender, RoutedEventArgs e) => LoadData();

    private void treeListControl_MouseDoubleClick(object sender, MouseButtonEventArgs e) => ModifyButton_Click(sender, e);

    public sealed class OrgViewModel
    {
        public string OrganizationId { get; set; }
        public string ParentOrganizationId { get; set; }
        public string Name { get; set; }
        public string ShortName { get; set; }
        public string Type { get; set; }
        public string Leader { get; set; }
        public string ConnetPerson { get; set; }
        public string Phone { get; set; }
        public short? Sort { get; set; }
        public byte? InstitutionId { get; set; }
        public string InstitutionName { get; set; }
        public bool IsExpanded { get; set; } = true;
    }
}
