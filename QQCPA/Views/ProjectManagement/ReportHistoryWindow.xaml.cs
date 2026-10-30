using DevExpress.Xpf.Core;
using DevExpress.Xpf.Grid;
using Microsoft.EntityFrameworkCore;
using QQCPA.Config;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using System;
using System.Linq;
using System.Windows;

namespace QQCPA.Views.ProjectManagement;

/// <summary>报告修改历史列表（Proj_SignReport）。新增/编辑记录保存后由
/// ReportModificationService 建“历史文件/报告修改 # {SignReportID}”目录并发群聊通知。
/// 打开文件夹由宿主传入回调（项目窗口右列文件管理）；独立打开时只提示路径。</summary>
public partial class ReportHistoryWindow : DXWindow
{
    private readonly SageLightDbContext _db = new();
    private readonly ReportModificationService _service = new();
    private readonly int _reportId;
    private readonly Action<string>? _openFolder;
    private readonly ProjReportInfo? _report;
    private readonly bool _readOnly;

    public ReportHistoryWindow(int reportId, Action<string>? openFolder = null, bool readOnly = false)
    {
        InitializeComponent();
        _reportId = reportId;
        _openFolder = openFolder;
        _readOnly = readOnly;
        _report = _db.ProjReportInfos.FirstOrDefault(r => r.ReportId == reportId);
        TxtReportInfo.Text = _report == null
            ? $"报告 ID: {reportId}（报告不存在）"
            : $"报告: {_report.SunReportNumber} | 项目ID: {_report.ProjectId} | 创建时间: {_report.CreateTime:yyyy-MM-dd}";
        ApplyReadOnly();
        LoadData();
    }

    /// <summary>监控详情页等只读宿主：隐藏新增/编辑/删除/流程按钮，双击也不进入编辑。</summary>
    private void ApplyReadOnly()
    {
        if (!_readOnly) return;
        BtnAdd.Visibility = Visibility.Collapsed;
        BtnEdit.Visibility = Visibility.Collapsed;
        BtnDelete.Visibility = Visibility.Collapsed;
        BtnStartFlow.Visibility = Visibility.Collapsed;
        BtnGotoFlow.Visibility = Visibility.Collapsed;
    }

    private void LoadData()
    {
        var selectedId = SelectedRow?.SignReportId;
        var rows = _service.Load(_reportId);
        gridControl.ItemsSource = rows;

        // 重绑 ItemsSource 会丢掉焦点行；按 SignReportId 恢复，流程图不会因为刷新/流转而消失。
        if (selectedId.HasValue)
        {
            var index = rows.FindIndex(r => r.SignReportId == selectedId.Value);
            if (index >= 0)
                gridView.FocusedRowHandle = index;
        }

        LoadSelectedFlow();
    }

    private ReportModificationRow? SelectedRow =>
        gridControl.GetFocusedRow() as ReportModificationRow;

    private void GridView_FocusedRowChanged(object sender, FocusedRowChangedEventArgs e)
        => LoadSelectedFlow();

    /// <summary>选中行 → 该修改记录自己的流程节点示意图（模块 003002003）。
    /// 数据源与报告窗口一致：FlowProgressBuilder 的纯规则 + 相同的格子模板。</summary>
    private void LoadSelectedFlow()
    {
        var row = SelectedRow;
        if (row == null)
        {
            ShowFlowHint("");
            return;
        }

        var state = ReportFlowService.LoadByGuid(_db, row.TransationGuid,
            ReportFlowService.ModificationModuleId);

        if (!state.HasRecords || state.Progress.Count == 0)
        {
            ShowFlowHint(state.HasGuid
                ? "该修改流程尚未启动"
                : "该修改记录没有流程实例（历史数据）");
            return;
        }

        FlowProgressItems.ItemsSource = state.Progress;
        FlowProgressBorder.Visibility = Visibility.Visible;
        TxtFlowHint.Text = "";
        TxtFlowHint.Visibility = Visibility.Collapsed;
    }

    private void ShowFlowHint(string text)
    {
        FlowProgressItems.ItemsSource = null;
        FlowProgressBorder.Visibility = Visibility.Collapsed;
        TxtFlowHint.Text = text;
        TxtFlowHint.Visibility = string.IsNullOrEmpty(text)
            ? Visibility.Collapsed
            : Visibility.Visible;
    }

    /// <summary>直测缝：选中指定修改记录并加载节点示意图（不依赖鼠标点选网格）。</summary>
    public void SelectRowForTest(int signReportId)
    {
        if (gridControl.ItemsSource is System.Collections.IEnumerable items)
        {
            var index = 0;
            foreach (var item in items)
            {
                if (item is ReportModificationRow r && r.SignReportId == signReportId)
                {
                    gridView.FocusedRowHandle = index;
                    break;
                }
                index++;
            }
        }
        LoadSelectedFlow();
    }

    private void BtnAdd_Click(object sender, RoutedEventArgs e)
    {
        if (_report == null)
        {
            MessageBox.Show("报告不存在，无法新增修改记录。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var window = new ReportModificationEditWindow(_report) { Owner = this };
        if (window.ShowDialog() == true) LoadData();
    }

    private void BtnEdit_Click(object sender, RoutedEventArgs e) => EditSelected();

    private void Grid_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e) => EditSelected();

    private void EditSelected()
    {
        if (_readOnly) return;
        var row = SelectedRow;
        if (row == null || _report == null) return;

        var entity = SelectedEntity();
        if (entity == null)
        {
            MessageBox.Show("修改记录不存在或已被删除。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            LoadData();
            return;
        }

        var window = new ReportModificationEditWindow(_report, entity) { Owner = this };
        if (window.ShowDialog() == true) LoadData();
    }

    /// <summary>取选中的修改记录实体（AsNoTracking：流程刚更新过状态时不能读旧跟踪值）。</summary>
    private ProjSignReport? SelectedEntity()
    {
        var row = SelectedRow;
        return row == null
            ? null
            : _db.ProjSignReports.AsNoTracking().FirstOrDefault(s => s.SignReportId == row.SignReportId);
    }

    private void BtnDelete_Click(object sender, RoutedEventArgs e)
    {
        var row = SelectedRow;
        if (row == null)
        {
            MessageBox.Show("请选择要删除的修改记录。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (MessageBox.Show($"确认删除修改记录「{row.Title}」？", "确认删除",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        if (!_service.Delete(row.SignReportId))
        {
            MessageBox.Show("已经启动报告修改流程，不能删除！", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        LoadData();
    }

    private void BtnRefresh_Click(object sender, RoutedEventArgs e) => LoadData();

    private async void BtnOpenFolder_Click(object sender, RoutedEventArgs e)
    {
        var sign = SelectedEntity();
        if (sign == null || _report == null)
        {
            MessageBox.Show("请选择修改记录。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var relativePath = ReportFolderNaming.ModFolder(sign);
        if (_openFolder == null)
        {
            MessageBox.Show($"请在项目窗口的文件管理中打开：\n{relativePath}", "提示",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        try
        {
            // 目录/通知可能因上次离线失败而缺失；打开时幂等补建（已存在则不重复通知）。
            // 只读宿主不触发写操作。
            if (!_readOnly)
                await _service.EnsureFolderAsync(_report, sign);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"修改文件夹/群聊通知创建失败：{ex.Message}\n\n仍将打开文件管理。", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        _openFolder(relativePath);
    }

    private void BtnStartFlow_Click(object sender, RoutedEventArgs e)
    {
        var sign = SelectedEntity();
        if (sign == null || _report == null)
        {
            MessageBox.Show("请选择修改记录。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (!ReportModificationService.CanStartFlow(sign.Status))
        {
            MessageBox.Show("当前状态不能启动流程（只有未开始状态可启动）。", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        OpenFlowWindow(sign, isStart: true);
    }

    private void BtnGotoFlow_Click(object sender, RoutedEventArgs e)
    {
        var sign = SelectedEntity();
        if (sign == null || _report == null)
        {
            MessageBox.Show("请选择修改记录。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (!ReportModificationService.CanGotoFlow(sign.Status))
        {
            MessageBox.Show("当前状态不能流转。", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (!IsCurrentHandler(sign.TransationGuid) && !ProjectFilePermission.IsProjectChangeUser(_db))
        {
            MessageBox.Show("当前用户不是该流程的处理人，不能流转。", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        OpenFlowWindow(sign, isStart: false);
    }

    private void OpenFlowWindow(ProjSignReport sign, bool isStart)
    {
        var flowWindow = new FlowWindow(
            ReportFlowModuleId, isStart, sign.TransationGuid, ProjectServiceTypeId)
        {
            Owner = this
        };
        flowWindow.ShowDialog();
        if (flowWindow.IsSuccessStart || flowWindow.IsSuccessGoto || flowWindow.IsSuccessBack)
            LoadData();
    }

    /// <summary>报告修改流程模块号固定为 003002003（ProjectInfoPage 003002 + 子模块 003）。
    /// 从 DataConfig 取，避免历史窗口被监控页等宿主打开时 Session.CurrentModuleId 不是项目模块。</summary>
    private static string ReportFlowModuleId =>
        DataConfigModel.Instance.ModuleIDByPage.TryGetValue("ProjectInfoPage", out var moduleId)
        && !string.IsNullOrWhiteSpace(moduleId)
            ? moduleId + "003"
            : "003002003";

    private int? ProjectServiceTypeId =>
        _report == null
            ? null
            : _db.ProjBaseInfos.AsNoTracking()
                .Where(p => p.ProjectId == _report.ProjectId)
                .Select(p => (int?)p.ServiceTypeId)
                .FirstOrDefault();

    /// <summary>当前用户是否是该 GUID 当前节点的待处理人（逗号分隔的 ToDoUser）。</summary>
    private bool IsCurrentHandler(string? transationGuid)
    {
        var user = Session.CurrentUser;
        if (user == null || string.IsNullOrWhiteSpace(transationGuid)) return false;

        var todo = _db.FlowDealTransations.AsNoTracking()
            .Where(t => t.TransationGuid == transationGuid && t.IsCurrentDeal)
            .Select(t => t.ToDoUser)
            .FirstOrDefault();
        if (string.IsNullOrWhiteSpace(todo)) return false;

        return todo.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Any(x => int.TryParse(x.Trim(), out var id) && id == user.UserId);
    }
}
