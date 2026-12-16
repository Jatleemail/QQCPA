using DevExpress.Xpf.Bars;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Services;
using QQCPA.Views.ProjectManagement;
using System.Linq;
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

    public MyProjectListPage()
    {
        InitializeComponent();
        LoadData();
    }

    private async void LoadData()
    {
        var userId = Session.CurrentUser?.UserId;
        var filtered = _db.ProjBaseInfos.AsNoTracking()
            .Where(p => p.SalesUserId == userId || p.PmuserId == userId);
        var rows = await ProjectListRowBuilder.BuildAsync(_db, filtered);
        gridControl.ItemsSource = rows;
    }

    private void BtnRefresh_ItemClick(object sender, ItemClickEventArgs e) => LoadData();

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
            LoadData();
    }
}
