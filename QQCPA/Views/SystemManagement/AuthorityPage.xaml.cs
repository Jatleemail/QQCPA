using DevExpress.Xpf.Grid;
using Microsoft.EntityFrameworkCore;
using Microsoft.Win32;
using QQCPA.Data;
using QQCPA.Models;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.SystemManagement;

public partial class AuthorityPage : UserControl
{
    private readonly SageLightDbContext _db = new();
    private List<AuthorityViewModel> _allRows = new();

    public AuthorityPage()
    {
        InitializeComponent();
    }

    private void Page_Loaded(object sender, RoutedEventArgs e)
    {
        LoadRoles();
        LoadAllData();
    }

    private void LoadRoles()
    {
        var roles = _db.SysRoles.AsNoTracking().OrderBy(r => r.Name).ToList();
        var withAll = new List<SysRole> { new SysRole { RoleId = 0, Name = "<全部角色>" } };
        withAll.AddRange(roles);
        CmbRole.ItemsSource = withAll;
        CmbRole.EditValue = (short)0;
    }

    private void LoadAllData()
    {
        _allRows = (from rm in _db.SysRoleModules.AsNoTracking()
                    join r in _db.SysRoles.AsNoTracking() on rm.RoleId equals r.RoleId
                    join m in _db.SysModules.AsNoTracking() on rm.ModuleId equals m.ModuleId
                    orderby r.Name, m.Sort, m.ModuleName
                    select new AuthorityViewModel
                    {
                        RoleId = r.RoleId,
                        RoleName = r.Name,
                        ModuleId = m.ModuleId,
                        ModuleName = m.ModuleName,
                        CanLook = (rm.CanLook ?? false) ? "✓" : "",
                        CanCreate = (rm.CanCreate ?? false) ? "✓" : "",
                        CanModify = (rm.CanModify ?? false) ? "✓" : "",
                        CanDelete = (rm.CanDelete ?? false) ? "✓" : "",
                        CanManage = (rm.CanManage ?? false) ? "✓" : ""
                    }).ToList();
        ApplyFilters();
    }

    private void ApplyFilters()
    {
        IEnumerable<AuthorityViewModel> q = _allRows;
        if (CmbRole.EditValue is short rid && rid != 0)
            q = q.Where(x => x.RoleId == rid);
        var keyword = TxtModuleSearch.Text?.Trim();
        if (!string.IsNullOrEmpty(keyword))
            q = q.Where(x => (x.ModuleName ?? "").Contains(keyword, System.StringComparison.OrdinalIgnoreCase));
        var list = q.ToList();
        gridControl.ItemsSource = list;
        DataCountText.Text = $"共 {list.Count} 条权限记录";
    }

    private void SearchButton_Click(object sender, RoutedEventArgs e) => ApplyFilters();

    private void RefreshButton_Click(object sender, RoutedEventArgs e) => LoadAllData();

    private void CmbRole_EditValueChanged(object sender, DevExpress.Xpf.Editors.EditValueChangedEventArgs e) => ApplyFilters();
    private void TxtModuleSearch_EditValueChanged(object sender, DevExpress.Xpf.Editors.EditValueChangedEventArgs e) => ApplyFilters();

    private void ExportButton_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Filter = "Excel 文件 (*.xlsx)|*.xlsx",
            FileName = $"角色权限_{System.DateTime.Now:yyyyMMddHHmmss}.xlsx"
        };
        if (dlg.ShowDialog() != true) return;
        gridControl.View.ExportToXlsx(dlg.FileName);
        MessageBox.Show($"已导出到\n{dlg.FileName}", "导出成功");
    }

    public sealed class AuthorityViewModel
    {
        public short RoleId { get; set; }
        public string RoleName { get; set; }
        public string ModuleId { get; set; }
        public string ModuleName { get; set; }
        public string CanLook { get; set; }
        public string CanCreate { get; set; }
        public string CanModify { get; set; }
        public string CanDelete { get; set; }
        public string CanManage { get; set; }
    }
}
