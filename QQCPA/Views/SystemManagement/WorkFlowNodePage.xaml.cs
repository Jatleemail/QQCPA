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
using System.Windows.Media;

namespace QQCPA.Views.SystemManagement;

/// <summary>
/// 节点配置页 —— 对应老系统 WorkFlowNodePage。
/// 节点按 Flow_Node.FlowID = Flow_BaseInfo.FlowID 加载（不是 FormTypeID）。
/// </summary>
public partial class WorkFlowNodePage : UserControl
{
    private readonly SageLightDbContext _db = new();
    private readonly int _flowId;
    private readonly string _flowName;
    private readonly string _moduleId;

    private Dictionary<int, string> _userNameMap = new();
    private Dictionary<short, string> _roleNameMap = new();
    private Dictionary<short, string> _methodNameMap = new();
    private Dictionary<short, string> _ruleNameMap = new();
    private Dictionary<short, string> _statusNameMap = new();

    public WorkFlowNodePage(int flowId, string flowName)
    {
        InitializeComponent();
        _flowId = flowId;
        _flowName = flowName ?? string.Empty;

        // 节点状态字典取决于表单类型所属模块（发票模块用 Fina_InvoiceState）
        _moduleId = _db.FlowBaseInfos.AsNoTracking()
            .Where(f => f.FlowId == flowId)
            .Select(f => f.FormType.ModuleId)
            .FirstOrDefault() ?? string.Empty;

        TxtTitle.Text = $"流程节点配置 — {_flowName}";
        Loaded += (s, e) => { LoadLookups(); LoadData(); ApplyPermissions(); };
    }

    /// <summary>节点配置沿用工作流管理的 008006 权限（老系统同一 _moduleID）。</summary>
    private const string ModuleCode = "008006";

    private void LoadLookups()
    {
        _userNameMap = _db.SysUsers.AsNoTracking().ToDictionary(u => u.UserId, u => u.Name);
        _roleNameMap = _db.SysRoles.AsNoTracking().ToDictionary(r => r.RoleId, r => r.Name);
        _methodNameMap = WorkflowConfigService.LoadCirculationMethods(_db)
            .ToDictionary(d => d.DictionaryId, d => d.Name);
        _ruleNameMap = WorkflowConfigService.LoadCirculationRules(_db)
            .ToDictionary(d => d.DictionaryId, d => d.Name);

        if (WorkflowConfigService.IsInvoiceModule(_moduleId))
        {
            _statusNameMap = WorkflowConfigService.LoadInvoiceStates(_db)
                .ToDictionary(d => d.DictionaryId, d => d.Name);
        }
        else
        {
            _statusNameMap = WorkflowConfigService.LoadProjectStatuses(_db)
                .ToDictionary(d => (short)d.ProjectDictionaryId, d => d.Name);
        }
    }

    private void ApplyPermissions()
    {
        BtnAdd.IsEnabled = Session.CanCreate(ModuleCode);
        BtnEdit.IsEnabled = Session.CanModify(ModuleCode);
        BtnDelete.IsEnabled = Session.CanDelete(ModuleCode);
        BtnMoveUp.IsEnabled = Session.CanModify(ModuleCode);
        BtnMoveDown.IsEnabled = Session.CanModify(ModuleCode);
    }

    private void LoadData()
    {
        var nodes = WorkflowConfigService.OrderNodes(
                _db.FlowNodes.AsNoTracking().Where(n => n.FlowId == _flowId).ToList())
            .ToList();
        var nodeNames = nodes.ToDictionary(n => n.NodeId, n => n.NodeName);

        var vms = nodes.Select(n => new NodeViewModel
        {
            NodeId = n.NodeId,
            FlowId = n.FlowId,
            NodeName = n.NodeName,
            Sort = n.Sort,
            Roles = n.Roles,
            Users = n.Users,
            RoleNames = ResolveCsvNames(n.Roles, id =>
                short.TryParse(id, out var i) && _roleNameMap.TryGetValue(i, out var nm) ? nm : id),
            UserNames = ResolveCsvNames(n.Users, id =>
                int.TryParse(id, out var i) && _userNameMap.TryGetValue(i, out var nm) ? nm : id),
            CirculationMethod = n.CirculationMethod,
            MethodName = LookupName(_methodNameMap, n.CirculationMethod),
            CirculationRule = n.CirculationRule,
            RuleName = LookupName(_ruleNameMap, n.CirculationRule),
            Status = n.Status,
            StatusName = LookupName(_statusNameMap, n.Status),
            IsStartNode = n.IsStartNode,
            IsStartNodeText = n.IsStartNode ? "✓" : "",
            IsCreateNumber = n.IsCreateNumber,
            IsCreateNumberText = n.IsCreateNumber == true ? "✓" : "",
            NextNode = n.NextNode,
            NextNodeName = ResolveCsvNames(n.NextNode, id =>
                int.TryParse(id, out var i) && nodeNames.TryGetValue(i, out var nm) ? nm : id),
            NotifyText = BuildNotifyText(n.SendSms, n.SendEmail),
            SendSms = n.SendSms,
            SendEmail = n.SendEmail,
            Description = n.Description
        }).ToList();

        gridControl.ItemsSource = vms;
        RefreshPreview(vms);
    }

    private static string LookupName(Dictionary<short, string> map, short? id)
    {
        if (!id.HasValue) return "";
        return map.TryGetValue(id.Value, out var name) ? name : id.Value.ToString();
    }

    private static string BuildNotifyText(bool? sendSms, bool? sendEmail)
    {
        var parts = new List<string>();
        if (sendSms == true) parts.Add("短信");
        if (sendEmail == true) parts.Add("邮件");
        return string.Join("+", parts);
    }

    private static string ResolveCsvNames(string csv, Func<string, string> resolver)
    {
        if (string.IsNullOrWhiteSpace(csv)) return string.Empty;
        return string.Join(",", csv
            .Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(resolver));
    }

    private void RefreshPreview(List<NodeViewModel> nodes)
    {
        FlowPreview.Items.Clear();
        for (int i = 0; i < nodes.Count; i++)
        {
            var node = nodes[i];
            Color color;
            if (node.IsStartNode) color = (Color)ColorConverter.ConvertFromString("#FF22A06B");
            else if (i == nodes.Count - 1) color = (Color)ColorConverter.ConvertFromString("#FFE2574C");
            else color = (Color)ColorConverter.ConvertFromString("#FF0072C6");

            var border = new Border
            {
                Background = new SolidColorBrush(color),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(12, 8, 12, 8),
                Margin = new Thickness(4, 0, 4, 0),
                MinWidth = 100
            };
            var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            sp.Children.Add(new TextBlock
            {
                Text = node.NodeName,
                Foreground = Brushes.White,
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center
            });
            if (!string.IsNullOrEmpty(node.RoleNames))
                sp.Children.Add(new TextBlock
                {
                    Text = node.RoleNames,
                    Foreground = Brushes.White,
                    FontSize = 10,
                    Opacity = 0.85,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 2, 0, 0)
                });
            border.Child = sp;
            border.ToolTip = $"序号: {node.Sort}\n角色: {node.RoleNames}\n办理人: {node.UserNames}" +
                             $"\n办理方式: {node.MethodName}\n办理规则: {node.RuleName}\n状态: {node.StatusName}";
            FlowPreview.Items.Add(border);

            if (i < nodes.Count - 1)
            {
                FlowPreview.Items.Add(new TextBlock
                {
                    Text = "▶",
                    FontSize = 16,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(2, 0, 2, 0),
                    Foreground = (Brush)new BrushConverter().ConvertFromString("#888")
                });
            }
        }
    }

    private NodeViewModel GetSelected() => gridControl.GetFocusedRow() as NodeViewModel;

    private void BtnAdd_Click(object sender, RoutedEventArgs e)
    {
        if (!Session.CanCreate(ModuleCode))
        {
            MessageBox.Show("当前用户没有新增权限", "提示");
            return;
        }
        var nextSort = WorkflowConfigService.GetNextSort(_db, _flowId);
        var win = new WorkFlowNodeEditWindow(_flowId, nextSort, _moduleId);
        if (win.ShowDialog() == true) LoadData();
    }

    private void BtnEdit_Click(object sender, RoutedEventArgs e)
    {
        if (!Session.CanModify(ModuleCode))
        {
            MessageBox.Show("当前用户没有修改权限", "提示");
            return;
        }
        var sel = GetSelected();
        if (sel == null) { MessageBox.Show("请先选择一个节点", "提示"); return; }
        var node = _db.FlowNodes.AsNoTracking().FirstOrDefault(n => n.NodeId == sel.NodeId);
        if (node == null) { LoadData(); return; }
        var win = new WorkFlowNodeEditWindow(node, _moduleId);
        if (win.ShowDialog() == true) LoadData();
    }

    private void BtnDelete_Click(object sender, RoutedEventArgs e)
    {
        if (!Session.CanDelete(ModuleCode))
        {
            MessageBox.Show("当前用户没有删除权限", "提示");
            return;
        }
        var sel = GetSelected();
        if (sel == null) { MessageBox.Show("请先选择一个节点", "提示"); return; }

        var referencing = _db.FlowNodes.AsNoTracking()
            .Where(n => n.FlowId == _flowId && n.NextNode != null &&
                        n.NextNode.Contains(sel.NodeId.ToString()))
            .Select(n => n.NodeName)
            .ToList();
        var warn = referencing.Count > 0
            ? $"\n注意：节点【{string.Join("、", referencing)}】把该节点设为下一步，删除后这些流转路径将失效。"
            : "";

        if (MessageBox.Show($"确认删除节点【{sel.NodeName}】?{warn}", "确认删除",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;

        var node = _db.FlowNodes.Find(sel.NodeId);
        if (node != null)
        {
            _db.FlowNodes.Remove(node);
            _db.SaveChanges();
            LoadData();
        }
    }

    private void BtnMoveUp_Click(object sender, RoutedEventArgs e) => MoveSelected(-1);
    private void BtnMoveDown_Click(object sender, RoutedEventArgs e) => MoveSelected(1);

    /// <summary>
    /// 上移/下移。先把当前显示顺序固化成 1..N 的 Sort（历史数据 Sort 为 NULL），
    /// 再交换相邻两个节点，避免 NULL 排序导致交换无效。
    /// </summary>
    private void MoveSelected(int delta)
    {
        if (!Session.CanModify(ModuleCode)) return;
        var sel = GetSelected();
        if (sel == null) return;

        var ordered = _currentNodes();
        var index = ordered.FindIndex(n => n.NodeId == sel.NodeId);
        var target = index + delta;
        if (index < 0 || target < 0 || target >= ordered.Count) return;

        (ordered[index], ordered[target]) = (ordered[target], ordered[index]);

        var entities = _db.FlowNodes.Where(n => n.FlowId == _flowId).ToList();
        for (int i = 0; i < ordered.Count; i++)
        {
            var entity = entities.FirstOrDefault(n => n.NodeId == ordered[i].NodeId);
            if (entity != null) entity.Sort = i + 1;
        }
        _db.SaveChanges();
        LoadData();

        // 保持选中移动后的同一节点
        var refreshed = _currentNodes();
        gridView.FocusedRowHandle = refreshed.FindIndex(n => n.NodeId == sel.NodeId);
    }

    private List<NodeViewModel> _currentNodes()
        => gridControl.ItemsSource as List<NodeViewModel> ?? new List<NodeViewModel>();

    private void BtnRefresh_Click(object sender, RoutedEventArgs e)
    {
        LoadLookups();
        LoadData();
    }

    private void gridControl_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        => BtnEdit_Click(sender, e);

    public sealed class NodeViewModel
    {
        public int NodeId { get; set; }
        public int FlowId { get; set; }
        public string NodeName { get; set; }
        public int? Sort { get; set; }
        public string Roles { get; set; }
        public string Users { get; set; }
        public string RoleNames { get; set; }
        public string UserNames { get; set; }
        public short? CirculationMethod { get; set; }
        public string MethodName { get; set; }
        public short? CirculationRule { get; set; }
        public string RuleName { get; set; }
        public bool IsStartNode { get; set; }
        public string IsStartNodeText { get; set; }
        public bool? IsCreateNumber { get; set; }
        public string IsCreateNumberText { get; set; }
        public short? Status { get; set; }
        public string StatusName { get; set; }
        public string NextNode { get; set; }
        public string NextNodeName { get; set; }
        public string NotifyText { get; set; }
        public bool? SendSms { get; set; }
        public bool? SendEmail { get; set; }
        public string Description { get; set; }
    }
}
