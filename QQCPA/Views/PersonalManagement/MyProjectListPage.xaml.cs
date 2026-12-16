using DevExpress.Xpf.Bars;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Services;
using QQCPA.Views.ProjectManagement;
using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace QQCPA.Views.PersonalManagement;

/// <summary>「我的项目」列表页（设计 2026-12-16 §3）：数据范围限定当前用户为业务人员或项目经理的项目，
/// 行构造/列口径复用 ProjectListPage 同款（ProjectListRowBuilder + ProjectListRow），
/// 双击行或点项目名称经 ProjectWindowLauncher 打开项目窗（编辑权限由 ProjectWindow 内部既有判定负责）。</summary>
public partial class MyProjectListPage : UserControl
{
    private readonly SageLightDbContext _db = new();

    /// <summary>直测用只读视图（必须 public：本仓没有 InternalsVisibleTo，同 ProjectListPage 惯例）。</summary>
    public DevExpress.Xpf.Grid.GridControl GridControlForTest => gridControl;

    /// <summary>加载代次：连点刷新/构造期加载与手动刷新重叠时，只让最后一次的结果落地（丢弃过期结果）。</summary>
    private int _loadGeneration;

    public MyProjectListPage()
    {
        InitializeComponent();
        _ = LoadDataAsync();
    }

    /// <summary>加载我的项目列表（设计 2026-12-16 §3）。public 供直测并发重入场景。
    /// 每次加载使用独立 DbContext（不与他人共享），避免同一上下文并发操作抛
    /// InvalidOperationException（评审 Important #1）；加载异常走消息框，不冒泡成未处理异常。</summary>
    public async Task LoadDataAsync()
    {
        var generation = ++_loadGeneration;
        try
        {
            var userId = Session.CurrentUser?.UserId;
            using var db = new SageLightDbContext();
            var filtered = db.ProjBaseInfos.AsNoTracking()
                .Where(p => p.SalesUserId == userId || p.PmuserId == userId);
            var rows = await ProjectListRowBuilder.BuildAsync(db, filtered);
            if (generation != _loadGeneration) return;   // 过期结果丢弃
            gridControl.ItemsSource = rows;
        }
        catch (Exception ex)
        {
            if (generation != _loadGeneration) return;
            MessageBox.Show($"加载我的项目失败: {ex.Message}\n{ex.InnerException?.Message}",
                "数据加载错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void BtnRefresh_ItemClick(object sender, ItemClickEventArgs e) => _ = LoadDataAsync();

    private void Grid_MouseDoubleClick(object sender, MouseButtonEventArgs e) => OpenFocusedProject();

    private void NameCell_Click(object sender, MouseButtonEventArgs e) => OpenFocusedProject();

    /// <summary>打开焦点行对应的 ProjectWindow（双击与名称格点击共用）。
    /// 编辑权限不在本页判定——ProjectWindow 内部既有逻辑（模块权限位 + 项目状态 + 处理人门禁）负责。</summary>
    public void OpenFocusedProject()
    {
        var row = gridControl.GetFocusedRow() as ProjectListRow;
        if (row == null) return;

        // 懒加载：Model 在列表行构造时为 null，需要时再查（同 ProjectListPage.OpenEditWindow）
        row.Model ??= _db.ProjBaseInfos.AsNoTracking().First(p => p.ProjectId == row.ProjectId);

        if (ProjectWindowLauncher.Open(Window.GetWindow(this), row.Model) == true)
            _ = LoadDataAsync();
    }
}
