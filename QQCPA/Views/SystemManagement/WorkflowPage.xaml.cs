using DevExpress.Xpf.Core;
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

/// <summary>
/// 工作流管理（008006）—— 对应老系统 WorkflowPage。
///
/// 三层数据：Flow_FormType（表单类型）→ Flow_BaseInfo（流程）→ Flow_Node（节点）。
/// 老系统左树选择表单类型/流程，右侧属性面板；本页用上下两个表格实现同样的主从关系。
/// 节点的归属必须是 Flow_BaseInfo.FlowID（运行期 FlowWindow 也按此加载）。
/// </summary>
public partial class WorkflowPage : UserControl
{
    private readonly SageLightDbContext _db = new();
    private List<FormTypeRow> _allFormTypes = new();
    private List<FlowRow> _currentFlows = new();
    private Dictionary<string, string> _moduleNameMap = new();
    private Dictionary<int, string> _serviceTypeNameMap = new();
    private Dictionary<int, string> _userNameMap = new();

    public WorkflowPage()
    {
        InitializeComponent();
    }

    /// <summary>
    /// 工作流管理的权限模块编号。页面既可能从菜单 008006 进入，
    /// 也可能从「系统管理」一级页卡片进入（此时 CurrentModuleId = 008），
    /// 因此固定按 008006 取权限，与老系统 WorkFlowPage 的 _moduleID 一致。
    /// </summary>
    private const string ModuleCode = "008006";

    private void Page_Loaded(object sender, RoutedEventArgs e)
    {
        LoadLookups();
        ReloadAll();
        ApplyPermissions();
    }

    private void LoadLookups()
    {
        var modules = _db.SysModules.AsNoTracking()
            .OrderBy(m => m.Sort).ThenBy(m => m.ModuleName).ToList();
        _moduleNameMap = modules.ToDictionary(m => m.ModuleId, m => m.ModuleName);
        var filterList = new List<SysModule>
        {
            new SysModule { ModuleId = "", ModuleName = "<全部模块>" }
        };
        filterList.AddRange(modules);
        var currentFilter = (CmbModuleFilter.SelectedItem as SysModule)?.ModuleId ?? "";
        CmbModuleFilter.ItemsSource = filterList;
        CmbModuleFilter.DisplayMember = "ModuleName";
        var filterIndex = filterList.FindIndex(m => m.ModuleId == currentFilter);
        CmbModuleFilter.SelectedIndex = filterIndex >= 0 ? filterIndex : 0;

        _serviceTypeNameMap = WorkflowConfigService.LoadServiceTypes(_db)
            .ToDictionary(d => d.FileDictionaryId, d => d.Name);
        _userNameMap = _db.SysUsers.AsNoTracking()
            .ToDictionary(u => u.UserId, u => u.Name);
    }

    private void ReloadAll()
    {
        var selectedFormTypeId = (formTypeGrid.GetFocusedRow() as FormTypeRow)?.FormTypeId;
        var selectedFlowId = (flowGrid.GetFocusedRow() as FlowRow)?.FlowId;
        LoadFormTypes(selectedFormTypeId, selectedFlowId);
        ApplyPermissions();
    }

    private void LoadFormTypes(int? keepFormTypeId = null, int? keepFlowId = null)
    {
        var flowCounts = _db.FlowBaseInfos.AsNoTracking()
            .GroupBy(f => f.FormTypeId)
            .Select(g => new { FormTypeId = g.Key, Count = g.Count() })
            .ToDictionary(x => x.FormTypeId, x => x.Count);

        _allFormTypes = _db.FlowFormTypes.AsNoTracking()
            .OrderBy(f => f.FormTypeName)
            .ToList()
            .Select(f => new FormTypeRow
            {
                FormTypeId = f.FormTypeId,
                FormTypeName = f.FormTypeName,
                ModuleId = f.ModuleId,
                ModuleName = _moduleNameMap.TryGetValue(f.ModuleId ?? "", out var mn) ? mn : f.ModuleId,
                ServiceTypeId = f.ServiceTypeId,
                ServiceTypeName = f.ServiceTypeId.HasValue &&
                                  _serviceTypeNameMap.TryGetValue(f.ServiceTypeId.Value, out var sn)
                    ? sn : "",
                FlowCount = flowCounts.TryGetValue(f.FormTypeId, out var fc) ? fc : 0,
                Description = f.Description,
                CreateTime = f.CreateTime
            })
            .ToList();

        ApplyFormTypeFilter(keepFormTypeId, keepFlowId);
    }

    private void ApplyFormTypeFilter(int? keepFormTypeId = null, int? keepFlowId = null)
    {
        IEnumerable<FormTypeRow> query = _allFormTypes;
        var moduleId = (CmbModuleFilter.SelectedItem as SysModule)?.ModuleId;
        if (!string.IsNullOrEmpty(moduleId))
            query = query.Where(f => f.ModuleId == moduleId);

        var list = query.ToList();
        formTypeGrid.ItemsSource = list;
        FormTypeCountText.Text = $"共 {list.Count} 个表单类型";

        var targetIndex = keepFormTypeId.HasValue
            ? list.FindIndex(f => f.FormTypeId == keepFormTypeId.Value)
            : (list.Count > 0 ? 0 : -1);
        if (targetIndex < 0 && list.Count > 0) targetIndex = 0;

        formTypeGridView.FocusedRowHandle = targetIndex;
        LoadFlowsForSelected(keepFlowId);
        UpdateFlowButtons();
    }

    private void FormTypeGrid_FocusedRowChanged(object sender, DevExpress.Xpf.Grid.FocusedRowChangedEventArgs e)
    {
        LoadFlowsForSelected();
        UpdateFlowButtons();
    }

    private void LoadFlowsForSelected(int? keepFlowId = null)
    {
        var formType = formTypeGrid.GetFocusedRow() as FormTypeRow;
        if (formType == null)
        {
            _currentFlows = new List<FlowRow>();
            flowGrid.ItemsSource = _currentFlows;
            FlowCountText.Text = "";
            return;
        }

        var flows = _db.FlowBaseInfos.AsNoTracking()
            .Where(f => f.FormTypeId == formType.FormTypeId)
            .OrderBy(f => f.FlowName).ThenBy(f => f.Version)
            .ToList();
        var flowIds = flows.Select(f => f.FlowId).ToList();

        var nodeCounts = _db.FlowNodes.AsNoTracking()
            .Where(n => flowIds.Contains(n.FlowId))
            .GroupBy(n => n.FlowId)
            .Select(g => new { FlowId = g.Key, Count = g.Count() })
            .ToDictionary(x => x.FlowId, x => x.Count);

        // 实例 = 同一 FlowID 下按 TransationGUID 去重
        var instanceCounts = _db.FlowDealTransations.AsNoTracking()
            .Where(t => t.FlowId.HasValue && flowIds.Contains(t.FlowId.Value))
            .Select(t => new { FlowId = t.FlowId.Value, t.TransationGuid })
            .ToList()
            .GroupBy(x => x.FlowId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.TransationGuid).Distinct().Count());

        _currentFlows = flows.Select(f => new FlowRow
        {
            FlowId = f.FlowId,
            FormTypeId = f.FormTypeId,
            FlowName = f.FlowName,
            Version = f.Version,
            NodeCount = nodeCounts.TryGetValue(f.FlowId, out var nc) ? nc : 0,
            InstanceCount = instanceCounts.TryGetValue(f.FlowId, out var ic) ? ic : 0,
            CreateUserId = f.CreateUserId,
            CreateUserName = f.CreateUserId.HasValue &&
                             _userNameMap.TryGetValue(f.CreateUserId.Value, out var un)
                ? un : "",
            CreateTime = f.CreateTime,
            Description = f.Description
        }).ToList();

        flowGrid.ItemsSource = _currentFlows;
        FlowCountText.Text = $"共 {_currentFlows.Count} 个流程";

        var index = keepFlowId.HasValue
            ? _currentFlows.FindIndex(f => f.FlowId == keepFlowId.Value)
            : (_currentFlows.Count > 0 ? 0 : -1);
        if (index < 0 && _currentFlows.Count > 0) index = 0;
        flowGridView.FocusedRowHandle = index;
    }

    private void UpdateFlowButtons()
    {
        var hasFormType = formTypeGrid.GetFocusedRow() is FormTypeRow;
        var hasFlow = flowGrid.GetFocusedRow() is FlowRow;
        ModifyFormTypeButton.IsEnabled = hasFormType && Session.CanModify(ModuleCode);
        DeleteFormTypeButton.IsEnabled = hasFormType && Session.CanDelete(ModuleCode);
        CreateFlowButton.IsEnabled = hasFormType && Session.CanCreate(ModuleCode);
        ModifyFlowButton.IsEnabled = hasFlow && Session.CanModify(ModuleCode);
        DeleteFlowButton.IsEnabled = hasFlow && Session.CanDelete(ModuleCode);
        NodeButton.IsEnabled = hasFlow &&
            (Session.CanCreate(ModuleCode) || Session.CanModify(ModuleCode));
        ViewFlowButton.IsEnabled = hasFlow;
    }

    private void ApplyPermissions()
    {
        CreateFormTypeButton.IsEnabled = Session.CanCreate(ModuleCode);
        UpdateFlowButtons();
    }

    // ============================ 表单类型 ============================

    private void CreateFormTypeButton_Click(object sender, RoutedEventArgs e)
    {
        if (!Session.CanCreate(ModuleCode))
        {
            MessageBox.Show("当前用户没有新增权限", "提示");
            return;
        }
        var win = new WorkFlowFormTypeEditWindow();
        if (win.ShowDialog() == true)
            LoadFormTypes(win.SavedFormTypeId);
    }

    private void ModifyFormTypeButton_Click(object sender, RoutedEventArgs e)
    {
        if (!Session.CanModify(ModuleCode))
        {
            MessageBox.Show("当前用户没有修改权限", "提示");
            return;
        }
        var selected = formTypeGrid.GetFocusedRow() as FormTypeRow;
        if (selected == null)
        {
            MessageBox.Show("请先选择一个表单类型", "提示");
            return;
        }
        var entity = _db.FlowFormTypes.AsNoTracking()
            .FirstOrDefault(f => f.FormTypeId == selected.FormTypeId);
        if (entity == null) { ReloadAll(); return; }

        var win = new WorkFlowFormTypeEditWindow(entity);
        if (win.ShowDialog() == true)
            LoadFormTypes(win.SavedFormTypeId);
    }

    private void DeleteFormTypeButton_Click(object sender, RoutedEventArgs e)
    {
        if (!Session.CanDelete(ModuleCode))
        {
            MessageBox.Show("当前用户没有删除权限", "提示");
            return;
        }
        var selected = formTypeGrid.GetFocusedRow() as FormTypeRow;
        if (selected == null)
        {
            MessageBox.Show("请先选择一个表单类型", "提示");
            return;
        }

        // 老系统规则：表单类型下存在任何流程（Flow_BaseInfo）时禁止删除
        var flowCount = _db.FlowBaseInfos.Count(f => f.FormTypeId == selected.FormTypeId);
        if (flowCount > 0)
        {
            MessageBox.Show($"该表单类型下有 {flowCount} 个流程，无法删除。请先删除流程。",
                "无法删除", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (MessageBox.Show($"确认删除表单类型【{selected.FormTypeName}】?",
                "确认删除", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;

        var entity = _db.FlowFormTypes.Find(selected.FormTypeId);
        if (entity != null)
        {
            _db.FlowFormTypes.Remove(entity);
            _db.SaveChanges();
        }
        LoadFormTypes();
    }

    private void FormTypeGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        => ModifyFormTypeButton_Click(sender, e);

    // ============================ 流程 ============================

    private void CreateFlowButton_Click(object sender, RoutedEventArgs e)
    {
        if (!Session.CanCreate(ModuleCode))
        {
            MessageBox.Show("当前用户没有新增权限", "提示");
            return;
        }
        var formType = formTypeGrid.GetFocusedRow() as FormTypeRow;
        if (formType == null)
        {
            MessageBox.Show("请先选择表单类型", "提示");
            return;
        }

        var win = new WorkFlowBaseInfoEditWindow(presetFormTypeId: formType.FormTypeId);
        if (win.ShowDialog() == true)
            LoadFormTypes(win.SavedFormTypeId, win.SavedFlowId);
    }

    private void ModifyFlowButton_Click(object sender, RoutedEventArgs e)
    {
        if (!Session.CanModify(ModuleCode))
        {
            MessageBox.Show("当前用户没有修改权限", "提示");
            return;
        }
        var selected = flowGrid.GetFocusedRow() as FlowRow;
        if (selected == null)
        {
            MessageBox.Show("请先选择一个流程", "提示");
            return;
        }
        var entity = _db.FlowBaseInfos.AsNoTracking()
            .FirstOrDefault(f => f.FlowId == selected.FlowId);
        if (entity == null) { LoadFormTypes(); return; }

        var win = new WorkFlowBaseInfoEditWindow(entity);
        if (win.ShowDialog() == true)
            LoadFormTypes(win.SavedFormTypeId, win.SavedFlowId);
    }

    private void DeleteFlowButton_Click(object sender, RoutedEventArgs e)
    {
        if (!Session.CanDelete(ModuleCode))
        {
            MessageBox.Show("当前用户没有删除权限", "提示");
            return;
        }
        var selected = flowGrid.GetFocusedRow() as FlowRow;
        if (selected == null)
        {
            MessageBox.Show("请先选择一个流程", "提示");
            return;
        }

        // 老系统规则：流程下存在节点时禁止删除
        var nodeCount = _db.FlowNodes.Count(n => n.FlowId == selected.FlowId);
        if (nodeCount > 0)
        {
            MessageBox.Show($"该流程下有 {nodeCount} 个节点，无法删除。请先删除节点。",
                "无法删除", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        // 存在流程实例时外键会阻止删除，提前给出可读提示
        if (selected.InstanceCount > 0)
        {
            MessageBox.Show($"该流程有 {selected.InstanceCount} 个流程实例，无法删除。",
                "无法删除", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (MessageBox.Show($"确认删除流程【{selected.FlowName}】?",
                "确认删除", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;

        var entity = _db.FlowBaseInfos.Find(selected.FlowId);
        if (entity != null)
        {
            _db.FlowBaseInfos.Remove(entity);
            _db.SaveChanges();
        }
        LoadFormTypes(selected.FormTypeId);
    }

    private void FlowGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        => ModifyFlowButton_Click(sender, e);

    // ============================ 节点 / 实例 ============================

    private void NodeButton_Click(object sender, RoutedEventArgs e)
    {
        var selected = flowGrid.GetFocusedRow() as FlowRow;
        if (selected == null)
        {
            MessageBox.Show("请先选择一个流程", "提示");
            return;
        }

        var nodeWin = new ThemedWindow
        {
            Title = $"节点配置 — {selected.FlowName}",
            Content = new WorkFlowNodePage(selected.FlowId, selected.FlowName),
            Width = 1180,
            Height = 720,
            WindowStartupLocation = WindowStartupLocation.CenterScreen
        };
        nodeWin.ShowDialog();
        LoadFormTypes(selected.FormTypeId, selected.FlowId);
    }

    private void ViewFlowButton_Click(object sender, RoutedEventArgs e)
    {
        var selected = flowGrid.GetFocusedRow() as FlowRow;
        if (selected == null)
        {
            MessageBox.Show("请先选择一个流程", "提示");
            return;
        }

        var nodeNames = _db.FlowNodes.AsNoTracking()
            .Where(n => n.FlowId == selected.FlowId)
            .ToDictionary(n => n.NodeId, n => n.NodeName);

        var rows = _db.FlowDealTransations.AsNoTracking()
            .Where(t => t.FlowId == selected.FlowId)
            .OrderByDescending(t => t.CreateTime)
            .ThenByDescending(t => t.TransationId)
            .ToList();

        var instances = rows
            .GroupBy(t => t.TransationGuid)
            .Select(g =>
            {
                var current = g.FirstOrDefault(t => t.IsCurrentDeal);
                var last = g.First();
                var currentNodeName = current?.NodeId is int nodeId &&
                                      nodeNames.TryGetValue(nodeId, out var nn)
                    ? nn : "";
                return new FlowInstanceRow
                {
                    TransationGuid = g.Key,
                    CurrentNodeName = currentNodeName,
                    ToDoUser = current?.ToDoUser ?? "",
                    IsRunning = current != null,
                    StatusText = current != null ? "进行中" : "已结束",
                    DealCount = g.Count(),
                    LastTime = last.CreateTime
                };
            })
            .OrderByDescending(x => x.IsRunning)
            .ThenByDescending(x => x.LastTime)
            .ToList();

        var grid = new DevExpress.Xpf.Grid.GridControl { ItemsSource = instances };
        grid.Columns.Add(new DevExpress.Xpf.Grid.GridColumn
        {
            FieldName = nameof(FlowInstanceRow.TransationGuid), Header = "流程实例 GUID", Width = 280
        });
        grid.Columns.Add(new DevExpress.Xpf.Grid.GridColumn
        {
            FieldName = nameof(FlowInstanceRow.CurrentNodeName), Header = "当前节点", Width = 120
        });
        grid.Columns.Add(new DevExpress.Xpf.Grid.GridColumn
        {
            FieldName = nameof(FlowInstanceRow.ToDoUser), Header = "待处理人", Width = 140
        });
        grid.Columns.Add(new DevExpress.Xpf.Grid.GridColumn
        {
            FieldName = nameof(FlowInstanceRow.StatusText), Header = "状态", Width = 80
        });
        grid.Columns.Add(new DevExpress.Xpf.Grid.GridColumn
        {
            FieldName = nameof(FlowInstanceRow.DealCount), Header = "处理记录数", Width = 90
        });
        grid.Columns.Add(new DevExpress.Xpf.Grid.GridColumn
        {
            FieldName = nameof(FlowInstanceRow.LastTime), Header = "最后更新时间", Width = 140
        });
        grid.View = new DevExpress.Xpf.Grid.TableView
        {
            ShowAutoFilterRow = true,
            ShowGroupPanel = false,
            AllowEditing = false,
            AutoWidth = false
        };

        new ThemedWindow
        {
            Title = $"流程实例 — {selected.FlowName}",
            Content = grid,
            Width = 900,
            Height = 560,
            WindowStartupLocation = WindowStartupLocation.CenterScreen
        }.ShowDialog();
    }

    private void RefreshButton_Click(object sender, RoutedEventArgs e)
    {
        LoadLookups();
        ReloadAll();
    }

    private void CmbModuleFilter_EditValueChanged(object sender,
        DevExpress.Xpf.Editors.EditValueChangedEventArgs e)
    {
        ApplyFormTypeFilter();
    }

    // ============================ 视图模型 ============================

    public sealed class FormTypeRow
    {
        public int FormTypeId { get; set; }
        public string FormTypeName { get; set; }
        public string ModuleId { get; set; }
        public string ModuleName { get; set; }
        public int? ServiceTypeId { get; set; }
        public string ServiceTypeName { get; set; }
        public int FlowCount { get; set; }
        public string Description { get; set; }
        public DateTime? CreateTime { get; set; }
    }

    public sealed class FlowRow
    {
        public int FlowId { get; set; }
        public int FormTypeId { get; set; }
        public string FlowName { get; set; }
        public short? Version { get; set; }
        public int NodeCount { get; set; }
        public int InstanceCount { get; set; }
        public int? CreateUserId { get; set; }
        public string CreateUserName { get; set; }
        public DateTime? CreateTime { get; set; }
        public string Description { get; set; }
    }

    public sealed class FlowInstanceRow
    {
        public string TransationGuid { get; set; }
        public string CurrentNodeName { get; set; }
        public string ToDoUser { get; set; }
        public bool IsRunning { get; set; }
        public string StatusText { get; set; }
        public int DealCount { get; set; }
        public DateTime? LastTime { get; set; }
    }
}
