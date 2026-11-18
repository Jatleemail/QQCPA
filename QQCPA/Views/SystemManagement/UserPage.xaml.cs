using DevExpress.Xpf.Grid;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace QQCPA.Views.SystemManagement;

public partial class UserPage : UserControl
{
    private readonly SageLightDbContext _db = new();
    private List<UserViewModel> _allUsers = new();
    private Dictionary<string, string> _orgNameMap = new();
    private Dictionary<short, string> _positionNameMap = new();
    private Dictionary<short, string> _statusNameMap = new();

    public UserPage()
    {
        InitializeComponent();
    }

    private void Page_Loaded(object sender, RoutedEventArgs e)
    {
        LoadDropdowns();
        LoadData();
    }

    private void LoadDropdowns()
    {
        // Department combo (with "NoRestrictions" placeholder)
        var orgs = _db.SysOrganizations.AsNoTracking().OrderBy(o => o.Name).ToList();
        _orgNameMap = orgs.ToDictionary(o => o.OrganizationId, o => o.Name);
        var orgList = new List<SysOrganization> { new SysOrganization { OrganizationId = "", Name = "<不限>" } };
        orgList.AddRange(orgs);
        CmbDepartment.ItemsSource = orgList;
        CmbDepartment.EditValue = "";

        // Position map
        var positions = _db.SysPositions.AsNoTracking().ToList();
        _positionNameMap = positions
            .Where(p => p.Name != null)
            .ToDictionary(p => p.PositionId, p => p.Name);

        // Status combo: 0=离职, 1=正常, 2=暂停
        var statuses = new[]
        {
            new { Name = "<不限>", Value = (short)-1 },
            new { Name = "正常", Value = (short)1 },
            new { Name = "暂停", Value = (short)2 },
            new { Name = "离职", Value = (short)0 }
        };
        CmbStatus.ItemsSource = statuses;
        CmbStatus.EditValue = (short)-1;
        _statusNameMap = new Dictionary<short, string>
        {
            { 0, "离职" }, { 1, "正常" }, { 2, "暂停" }
        };
    }

    private void LoadData()
    {
        // 「同步钉钉」属用户管理的高危操作：无 CanManage 时整页刷新/首次加载都保持禁用。
        SyncDingTalkButton.IsEnabled = CanManageUsers;

        var users = _db.SysUsers.AsNoTracking().OrderBy(u => u.LoginName).ToList();
        _allUsers = users.Select(u => new UserViewModel
        {
            UserId = u.UserId,
            LoginName = u.LoginName,
            Name = u.Name,
            Sex = u.Sex,
            Birthday = u.Birthday,
            OrganizationId = u.OrganizationId,
            DepartmentName = ResolveOrgNames(u.OrganizationId),
            Position = u.Position,
            PositionName = ResolvePositionName(u.Position),
            Phone = u.Phone,
            Email = u.Email,
            Status = u.Status,
            StatusText = _statusNameMap.TryGetValue(u.Status, out var s) ? s : u.Status.ToString(),
            CreateTime = u.CreateTime
        }).ToList();
        ApplyFilters();
    }

    private string ResolveOrgNames(string organizationId)
    {
        if (string.IsNullOrWhiteSpace(organizationId)) return string.Empty;
        var ids = organizationId.Split(',', StringSplitOptions.RemoveEmptyEntries);
        return string.Join(",", ids.Select(id => _orgNameMap.TryGetValue(id, out var n) ? n : id));
    }

    private string ResolvePositionName(string position)
    {
        if (string.IsNullOrWhiteSpace(position)) return string.Empty;
        if (short.TryParse(position, out var pid) && _positionNameMap.TryGetValue(pid, out var n))
            return n;
        return position;
    }

    private void ApplyFilters()
    {
        IEnumerable<UserViewModel> q = _allUsers;
        var name = TxtSearchName.Text?.Trim();
        if (!string.IsNullOrEmpty(name))
            q = q.Where(u => (u.Name ?? "").Contains(name, StringComparison.OrdinalIgnoreCase) ||
                              (u.LoginName ?? "").Contains(name, StringComparison.OrdinalIgnoreCase));

        var orgId = CmbDepartment.EditValue as string;
        if (!string.IsNullOrEmpty(orgId))
            q = q.Where(u => (u.OrganizationId ?? "").Split(',').Any(id => id == orgId));

        if (CmbStatus.EditValue is short st && st != -1)
            q = q.Where(u => u.Status == st);

        var list = q.ToList();
        UserGrid.ItemsSource = list;
        DataCountText.Text = $"共 {list.Count} 条记录";
    }

    private void SearchButton_Click(object sender, RoutedEventArgs e) => ApplyFilters();

    /// <summary>搜索面板展开宽度：维持原先写死在 ScrollViewer 上的 280（宽度现在归宿主列定义）。</summary>
    private const double SearchPanelDefaultWidth = 280;

    /// <summary>切换搜索面板（面板 + Splitter + 列宽一起切，拖过的宽度记在面板上）。
    /// 直测也走这里（理由同各列表页的 *ForTest 缝：本仓没有 InternalsVisibleTo）。</summary>
    public bool ToggleSearchPanel()
    {
        var visible = SearchPanelToggle.Toggle(SearchPanel, SearchSplitter, SearchColumn, SearchPanelDefaultWidth);
        SearchToggleBtn.Content = visible ? "收起面板" : "搜索面板";
        return visible;
    }

    private void SearchToggleBtn_Click(object sender, RoutedEventArgs e) => ToggleSearchPanel();

    /// <summary>直测用只读视图（必须是 public：本仓没有 InternalsVisibleTo）。</summary>
    public System.Windows.Controls.ScrollViewer SearchPanelForTest => SearchPanel;

    /// <summary>直测用只读视图（同上）：钉搜索面板列的宽度随显隐切换。</summary>
    public System.Windows.Controls.ColumnDefinition SearchColumnForTest => SearchColumn;

    private void ResetButton_Click(object sender, RoutedEventArgs e)
    {
        TxtSearchName.Text = string.Empty;
        CmbDepartment.EditValue = "";
        CmbStatus.EditValue = (short)-1;
        ApplyFilters();
    }

    private void TxtSearchName_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) ApplyFilters();
    }

    private void CmbDepartment_EditValueChanged(object sender, DevExpress.Xpf.Editors.EditValueChangedEventArgs e) => ApplyFilters();
    private void CmbStatus_EditValueChanged(object sender, DevExpress.Xpf.Editors.EditValueChangedEventArgs e) => ApplyFilters();

    private void CreateButton_Click(object sender, RoutedEventArgs e)
    {
        var win = new UserEditWindow();
        if (win.ShowDialog() == true) LoadData();
    }

    private void ModifyButton_Click(object sender, RoutedEventArgs e)
    {
        var vm = UserGrid.GetFocusedRow() as UserViewModel;
        if (vm == null)
        {
            MessageBox.Show("请先选择一条记录", "提示");
            return;
        }
        var user = _db.SysUsers.AsNoTracking().FirstOrDefault(u => u.UserId == vm.UserId);
        if (user == null) return;
        var win = new UserEditWindow(user);
        if (win.ShowDialog() == true) LoadData();
    }

    private void DeleteButton_Click(object sender, RoutedEventArgs e)
    {
        var vm = UserGrid.GetFocusedRow() as UserViewModel;
        if (vm == null)
        {
            MessageBox.Show("请先选择一条记录", "提示");
            return;
        }
        if (MessageBox.Show($"确认删除用户【{vm.Name}】?", "确认删除", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        var user = _db.SysUsers.Find(vm.UserId);
        if (user != null)
        {
            // Soft-delete: mark as 离职 (0) per old system behavior
            using (UserAuditLogService.Suppress())
            {
                user.Status = 0; // 离职
                _db.SaveChanges();
            }
            UserAuditLogService.WriteExplicit("用户管理", "删除", "用户", $"{vm.Name}（标记为离职）");
            LoadData();
        }
    }

    private void RefreshButton_Click(object sender, RoutedEventArgs e) => LoadData();

    /// <summary>用户管理模块编号（与 Sys_Module 对齐）。</summary>
    private const string UserManagementModuleId = "008003";

    /// <summary>高危操作「同步钉钉」要求用户管理-管理权限（CanManage）。</summary>
    private static bool CanManageUsers =>
        Session.RolePermissions.TryGetValue(UserManagementModuleId, out var access)
        && access.CanManage;

    /// <summary>
    /// 手动全量同步钉钉通讯录：权限闸门 → 二次确认 → 禁用按钮 → 拉取/落库 → 结果窗口 → finally 恢复。
    /// 按钮虽已按 CanManage 禁用，点击路径仍再判一次（防止外部调用/权限在页面生命周期内变化）。
    /// </summary>
    private async void SyncDingTalkButton_Click(object sender, RoutedEventArgs e)
    {
        if (!CanManageUsers)
        {
            MessageBox.Show("无权执行钉钉同步（需要用户管理-管理权限）", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (MessageBox.Show(
                "将从钉钉拉取最新通讯录，按姓名唯一匹配自动绑定（手工绑定不受影响）。是否继续？",
                "同步钉钉", MessageBoxButton.YesNo, MessageBoxImage.Question)
            != MessageBoxResult.Yes)
            return;

        SyncDingTalkButton.IsEnabled = false;
        try
        {
            DingTalkSyncResult result;
            try
            {
                using var db = new SageLightDbContext();
                var sync = new DingTalkSyncService(db, new DingTalkClientService());
                result = await sync.SyncAsync();
            }
            catch (Exception ex)
            {
                // 仅同步/落库异常标成「同步失败」；结果窗口自身的异常不在此列。
                MessageBox.Show($"同步钉钉失败：{ex.Message}", "错误",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            // async void 里结果窗口自身的异常（XAML/数据绑定/Owner）若不接住会直接崩应用，
            // 与同步/落库异常分开提示，行为其余不变。
            try
            {
                var window = new DingTalkSyncResultWindow(result);
                window.Owner = QQCPA.Views.KnowledgeManagement.ProgressDialog.PickOwnerWindow(
                    Application.Current?.Windows?.OfType<Window>() ?? Enumerable.Empty<Window>());
                window.ShowDialog();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"显示同步结果失败: {ex}");
                MessageBox.Show($"显示同步结果失败：{ex.Message}", "错误",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
        finally
        {
            SyncDingTalkButton.IsEnabled = CanManageUsers;
        }
    }

    private void UserGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e) => ModifyButton_Click(sender, e);

    public sealed class UserViewModel
    {
        public int UserId { get; set; }
        public string LoginName { get; set; }
        public string Name { get; set; }
        public string Sex { get; set; }
        public DateTime? Birthday { get; set; }
        public string OrganizationId { get; set; }
        public string DepartmentName { get; set; }
        public string Position { get; set; }
        public string PositionName { get; set; }
        public string Phone { get; set; }
        public string Email { get; set; }
        public short Status { get; set; }
        public string StatusText { get; set; }
        public DateTime? CreateTime { get; set; }
    }
}
