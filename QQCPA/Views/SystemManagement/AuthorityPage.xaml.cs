using DevExpress.Xpf.Bars;
using QQCPA.Data;
using System.Linq;
using System.Windows.Controls;

namespace QQCPA.Views.SystemManagement;

public partial class AuthorityPage : UserControl
{
    private readonly SageLightDbContext _db = new();

    public AuthorityPage()
    {
        InitializeComponent();

        CmbRole.ItemsSource = _db.SysRoles.OrderBy(r => r.Name).ToList();
        CmbRole.DisplayMember = "Name";
        CmbRole.ValueMember = "RoleId";

        LoadAllData();
    }

    private void LoadAllData()
    {
        var data = _db.SysRoles.Select(r => new
        {
            r.RoleId,
            r.Name,
            PermissionCount = _db.SysRoleModules.Count(rm => rm.RoleId == r.RoleId),
            Modules = string.Join(", ", _db.SysRoleModules
                .Where(rm => rm.RoleId == r.RoleId)
                .Join(_db.SysModules, rm => rm.ModuleId, m => m.ModuleId, (rm, m) => m.ModuleName)
                .ToList())
        }).ToList();

        gridControl.ItemsSource = data;
    }

    private void BtnSearch_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (CmbRole.EditValue is short roleId)
        {
            var data = _db.SysRoleModules
                .Where(rm => rm.RoleId == roleId)
                .Join(_db.SysModules, rm => rm.ModuleId, m => m.ModuleId, (rm, m) => new
                {
                    m.ModuleId,
                    m.ModuleName,
                    rm.CanLook,
                    rm.CanCreate,
                    rm.CanModify,
                    rm.CanDelete,
                    rm.CanManage
                })
                .OrderBy(x => x.ModuleName)
                .ToList();

            gridControl.ItemsSource = data;
        }
    }

    private void BtnRefresh_ItemClick(object sender, ItemClickEventArgs e) => LoadAllData();
}
