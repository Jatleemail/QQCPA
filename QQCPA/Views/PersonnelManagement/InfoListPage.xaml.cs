using DevExpress.Xpf.Bars;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace QQCPA.Views.PersonnelManagement;

public partial class InfoListPage : UserControl
{
    /// <summary>通知通告模块编码（工具栏权限位取自它，不用 Session.CurrentModuleId 拼码）。</summary>
    private const string NoticeModuleId = "005004";

    private readonly SageLightDbContext _db = new();

    /// <summary>直测用只读视图（必须 public：本仓没有 InternalsVisibleTo，同 ProjectListPage 惯例）。</summary>
    public DevExpress.Xpf.Bars.BarButtonItem BtnAddForTest => BtnAdd;
    public DevExpress.Xpf.Bars.BarButtonItem BtnEditForTest => BtnEdit;

    /// <summary>当前用户是否有通知修改权限（按钮与双击分支共用同一判定，不依赖控件启用态）。</summary>
    private bool _canModify = true;

    /// <summary>通知详情弹窗打开缝（直测可替换）。</summary>
    public static Action<SysInformation> OpenDetailDialog { get; set; } = DefaultOpenDetailDialog;

    /// <summary>通知编辑窗打开缝（直测可替换）：返回 true = 已保存 → 刷新列表。</summary>
    public static Func<SysInformation, bool> OpenEditDialog { get; set; } = DefaultOpenEditDialog;

    public InfoListPage()
    {
        InitializeComponent();
        SetToolbarPermission();
        LoadData();
    }

    /// <summary>按 005004 权限位启用「新增通知/编辑」（与 ProjectListPage.SetToolbar 同语义：
    /// 未登录放行 = 调试/离线模式；无模块权限记录时按钮保持默认可用——见 TC-INFO-01..03）。
    /// 「删除/查看详情/刷新」不设权限位，维持老系统行为。</summary>
    private void SetToolbarPermission()
    {
        if (!Session.IsLoggedIn) return;

        if (Session.RolePermissions.TryGetValue(NoticeModuleId, out var access))
        {
            BtnAdd.IsEnabled = access.CanCreate;
            _canModify = access.CanModify;
            BtnEdit.IsEnabled = _canModify;
        }
    }

    private void LoadData()
    {
        gridControl.ItemsSource = _db.SysInformations
            .OrderByDescending(i => i.CreateTime)
            .ToList();
    }

    private void BtnAdd_ItemClick(object sender, ItemClickEventArgs e)
    {
        var win = new InfoListEditWindow();
        if (win.ShowDialog() == true) LoadData();
    }

    private void BtnEdit_ItemClick(object sender, ItemClickEventArgs e)
    {
        var info = gridControl.GetFocusedRow() as SysInformation;
        if (info == null) return;
        if (OpenEditDialog(info)) LoadData();
    }

    private void BtnDelete_ItemClick(object sender, ItemClickEventArgs e)
    {
        var info = gridControl.GetFocusedRow() as SysInformation;
        if (info == null) return;

        if (MessageBox.Show($"确认删除通知 \"{info.Title}\"?", "确认", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
        {
            var entity = _db.SysInformations.Find(info.InformationId);
            if (entity != null)
            {
                _db.SysInformations.Remove(entity);
                _db.SaveChanges();
                LoadData();
            }
        }
    }

    private void BtnViewDetail_ItemClick(object sender, ItemClickEventArgs e)
    {
        var info = gridControl.GetFocusedRow() as SysInformation;
        if (info == null) return;

        OpenDetailDialog(info);
    }

    private void BtnRefresh_ItemClick(object sender, ItemClickEventArgs e) => LoadData();

    private void TableView_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        => HandleDoubleClick(gridControl.GetFocusedRow() as SysInformation);

    /// <summary>行双击入口（双击事件与直测共用）：无修改权限时改开「查看详情」（设计 2026-12-16 §2）。</summary>
    public void HandleDoubleClick(SysInformation? info)
    {
        if (info == null) return;

        if (!_canModify)
        {
            OpenDetailDialog(info);
            return;
        }

        if (OpenEditDialog(info)) LoadData();
    }

    private static bool DefaultOpenEditDialog(SysInformation info)
    {
        var win = new InfoListEditWindow(info);
        return win.ShowDialog() == true;
    }

    /// <summary>通知详情弹窗（与「查看详情」按钮同款包装）。</summary>
    private static void DefaultOpenDetailDialog(SysInformation info)
    {
        var detailPage = new InformationInfoPage(info.InformationId);
        new Window
        {
            Title = "通知详情",
            Content = detailPage,
            Width = 600,
            Height = 500,
            WindowStartupLocation = WindowStartupLocation.CenterScreen
        }.ShowDialog();
    }
}
