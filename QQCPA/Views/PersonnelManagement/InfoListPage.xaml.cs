using DevExpress.Xpf.Bars;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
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
            BtnEdit.IsEnabled = access.CanModify;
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
        var win = new InfoListEditWindow(info);
        if (win.ShowDialog() == true) LoadData();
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

        ShowDetail(info);
    }

    private void BtnRefresh_ItemClick(object sender, ItemClickEventArgs e) => LoadData();

    private void TableView_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        var info = gridControl.GetFocusedRow() as SysInformation;
        if (info == null) return;

        // 双击与工具栏同权限口径：无修改权限时改开「查看详情」（设计 2026-12-16 §2）。
        if (!BtnEdit.IsEnabled)
        {
            ShowDetail(info);
            return;
        }

        var win = new InfoListEditWindow(info);
        if (win.ShowDialog() == true) LoadData();
    }

    /// <summary>通知详情弹窗（与「查看详情」按钮同款包装）。</summary>
    private void ShowDetail(SysInformation info)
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
