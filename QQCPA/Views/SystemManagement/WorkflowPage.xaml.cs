using DevExpress.Xpf.Core;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace QQCPA.Views.SystemManagement;

public partial class WorkflowPage : UserControl
{
    private readonly SageLightDbContext _db = new();
    private List<WorkflowViewModel> _allFlows = new();
    private Dictionary<string, string> _moduleNameMap = new();

    public WorkflowPage()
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
        var modules = _db.SysModules.AsNoTracking().OrderBy(m => m.Sort).ThenBy(m => m.ModuleName).ToList();
        _moduleNameMap = modules.ToDictionary(m => m.ModuleId, m => m.ModuleName);
        var list = new List<SysModule> { new SysModule { ModuleId = "", ModuleName = "<全部模块>" } };
        list.AddRange(modules);
        CmbModuleFilter.ItemsSource = list;
        CmbModuleFilter.EditValue = "";
    }

    private void LoadData()
    {
        var flows = _db.FlowFormTypes.AsNoTracking().OrderBy(f => f.FormTypeName).ToList();
        var nodeCounts = _db.FlowNodes.AsNoTracking()
            .GroupBy(n => n.FlowId)
            .Select(g => new { FlowId = g.Key, Count = g.Count() })
            .ToDictionary(x => x.FlowId, x => x.Count);
        var instCounts = _db.FlowBaseInfos.AsNoTracking()
            .GroupBy(b => b.FormTypeId)
            .Select(g => new { FormTypeId = g.Key, Count = g.Count() })
            .ToDictionary(x => x.FormTypeId, x => x.Count);

        _allFlows = flows.Select(f => new WorkflowViewModel
        {
            FormTypeId = f.FormTypeId,
            FormTypeName = f.FormTypeName,
            ModuleId = f.ModuleId,
            ModuleName = _moduleNameMap.TryGetValue(f.ModuleId ?? "", out var n) ? n : f.ModuleId,
            ServiceTypeId = f.ServiceTypeId,
            Description = f.Description,
            CreateTime = f.CreateTime,
            NodeCount = nodeCounts.TryGetValue(f.FormTypeId, out var nc) ? nc : 0,
            InstanceCount = instCounts.TryGetValue(f.FormTypeId, out var ic) ? ic : 0
        }).ToList();
        ApplyFilters();
    }

    private void ApplyFilters()
    {
        IEnumerable<WorkflowViewModel> q = _allFlows;
        if (CmbModuleFilter.EditValue is string mid && !string.IsNullOrEmpty(mid))
            q = q.Where(f => f.ModuleId == mid);
        var list = q.ToList();
        gridControl.ItemsSource = list;
        DataCountText.Text = $"共 {list.Count} 个流程模板";
    }

    private void CmbModuleFilter_EditValueChanged(object sender, DevExpress.Xpf.Editors.EditValueChangedEventArgs e) => ApplyFilters();

    private void CreateButton_Click(object sender, RoutedEventArgs e)
    {
        var win = new WorkFlowFormTypeEditWindow();
        if (win.ShowDialog() == true) LoadData();
    }

    private void ModifyButton_Click(object sender, RoutedEventArgs e)
    {
        var sel = gridControl.GetFocusedRow() as WorkflowViewModel;
        if (sel == null) { MessageBox.Show("请先选择一条记录", "提示"); return; }
        var ft = _db.FlowFormTypes.AsNoTracking().FirstOrDefault(f => f.FormTypeId == sel.FormTypeId);
        if (ft == null) return;
        var win = new WorkFlowFormTypeEditWindow(ft);
        if (win.ShowDialog() == true) LoadData();
    }

    private void DeleteButton_Click(object sender, RoutedEventArgs e)
    {
        var sel = gridControl.GetFocusedRow() as WorkflowViewModel;
        if (sel == null) { MessageBox.Show("请先选择一条记录", "提示"); return; }
        if (sel.InstanceCount > 0)
        {
            MessageBox.Show($"该流程有 {sel.InstanceCount} 个流程实例，无法删除", "无法删除",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (MessageBox.Show($"确认删除流程模板【{sel.FormTypeName}】?\n相关节点配置将一并删除。",
                "确认删除", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;

        // delete nodes first
        var nodes = _db.FlowNodes.Where(n => n.FlowId == sel.FormTypeId).ToList();
        _db.FlowNodes.RemoveRange(nodes);
        var ft = _db.FlowFormTypes.Find(sel.FormTypeId);
        if (ft != null) _db.FlowFormTypes.Remove(ft);
        _db.SaveChanges();
        LoadData();
    }

    private void NodeButton_Click(object sender, RoutedEventArgs e)
    {
        var sel = gridControl.GetFocusedRow() as WorkflowViewModel;
        if (sel == null) { MessageBox.Show("请先选择一个流程模板", "提示"); return; }
        var nodeWin = new ThemedWindow
        {
            Title = $"节点配置 — {sel.FormTypeName}",
            Content = new WorkFlowNodePage(sel.FormTypeId, sel.FormTypeName),
            Width = 1100,
            Height = 700,
            WindowStartupLocation = WindowStartupLocation.CenterScreen
        };
        nodeWin.ShowDialog();
        LoadData();
    }

    private void ViewFlowButton_Click(object sender, RoutedEventArgs e)
    {
        var sel = gridControl.GetFocusedRow() as WorkflowViewModel;
        if (sel == null) { MessageBox.Show("请先选择一个流程模板", "提示"); return; }

        var instances = _db.FlowBaseInfos.AsNoTracking()
            .Where(b => b.FormTypeId == sel.FormTypeId)
            .OrderByDescending(b => b.CreateTime)
            .Select(b => new
            {
                b.FlowId,
                b.FlowName,
                b.Version,
                b.Flag,
                b.Description,
                b.CreateTime
            }).ToList();

        var grid = new DevExpress.Xpf.Grid.GridControl { ItemsSource = instances };
        grid.View = new DevExpress.Xpf.Grid.TableView
        {
            ShowAutoFilterRow = true,
            ShowGroupPanel = false,
            AllowEditing = false
        };

        new ThemedWindow
        {
            Title = $"流程实例 — {sel.FormTypeName}",
            Content = grid,
            Width = 900,
            Height = 560,
            WindowStartupLocation = WindowStartupLocation.CenterScreen
        }.ShowDialog();
    }

    private void RefreshButton_Click(object sender, RoutedEventArgs e) => LoadData();

    private void gridControl_MouseDoubleClick(object sender, MouseButtonEventArgs e) => ModifyButton_Click(sender, e);

    public sealed class WorkflowViewModel
    {
        public int FormTypeId { get; set; }
        public string FormTypeName { get; set; }
        public string ModuleId { get; set; }
        public string ModuleName { get; set; }
        public int? ServiceTypeId { get; set; }
        public string Description { get; set; }
        public System.DateTime? CreateTime { get; set; }
        public int NodeCount { get; set; }
        public int InstanceCount { get; set; }
    }
}
