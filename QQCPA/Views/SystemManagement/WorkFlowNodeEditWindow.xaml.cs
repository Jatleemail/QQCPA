using DevExpress.Xpf.Core;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows;

namespace QQCPA.Views.SystemManagement;

/// <summary>
/// 流程节点编辑窗口 —— 对应老系统 WorkFlowNodePage 右侧 DataForm。
///
/// 字段与字典取值：
///   办理方式 Sys_Dictionary(TableName=Flow_Node, Type=CirculationMethod) 215/216
///   办理规则 Sys_Dictionary(TableName=Flow_Node, Type=CirculationRule)   211/214
///   状态     项目模块 → Sys_ProjectDictionary(ProjectDictionary=Status) 90/92/93/94/95/96
///            发票模块(004003001) → Sys_Dictionary(Fina_InvoiceState)    249/250/251/252/263
///
/// 约束：节点名称同流程唯一；起始节点、生成编号节点全流程各仅一个（保存时清除其他节点）。
/// </summary>
public partial class WorkFlowNodeEditWindow : DXWindow
{
    private readonly SageLightDbContext _db = new();
    private readonly FlowNode? _editNode;
    private readonly int _flowId;
    private readonly string _moduleId;

    private ObservableCollection<CheckableRoleItem> _roleItems = new();
    private ObservableCollection<CheckableUserItem> _userItems = new();
    private ObservableCollection<CheckableNodeItem> _nodeItems = new();

    /// <summary>构造期给 CheckEdit 赋初值会触发 Checked 事件，此时不弹占用提示。</summary>
    private bool _isInitializing;

    public WorkFlowNodeEditWindow(FlowNode node, string moduleId)
    {
        InitializeComponent();
        _isInitializing = true;
        _editNode = node;
        _flowId = node.FlowId;
        _moduleId = moduleId ?? string.Empty;

        LoadDictionaries();
        LoadCheckLists(node.NodeId,
            WorkflowConfigService.ParseShortIds(node.Roles),
            WorkflowConfigService.ParseIntIds(node.Users),
            WorkflowConfigService.ParseIntIds(node.NextNode));

        TxtNodeName.Text = node.NodeName;
        // 历史节点 Sort 为 NULL：按当前显示位置回填，避免“打开即保存”把它挪到末尾。
        SpnOrder.Value = node.Sort ?? GetDisplaySort(node.NodeId);
        CmbCirculation.EditValue = node.CirculationMethod;
        CmbRule.EditValue = node.CirculationRule;
        CmbStatus.EditValue = node.Status;

        ChkStart.IsChecked = node.IsStartNode;
        ChkGenerateNumber.IsChecked = node.IsCreateNumber == true;
        ChkSendEmail.IsChecked = node.SendEmail == true;
        ChkSendSms.IsChecked = node.SendSms == true;
        TxtDescription.Text = node.Description ?? string.Empty;
        _isInitializing = false;
    }

    public WorkFlowNodeEditWindow(int flowId, int newSort, string moduleId)
    {
        InitializeComponent();
        _isInitializing = true;
        _editNode = null;
        _flowId = flowId;
        _moduleId = moduleId ?? string.Empty;

        LoadDictionaries();
        LoadCheckLists(0,
            new HashSet<short>(), new HashSet<int>(), new HashSet<int>());

        SpnOrder.Value = newSort;
        // 老系统默认办理方式 = 215（默认办理人）/ 办理规则 = 211（单人）
        CmbCirculation.EditValue = DefaultId(WorkflowConfigService.LoadCirculationMethods(_db), 215);
        CmbRule.EditValue = DefaultId(WorkflowConfigService.LoadCirculationRules(_db), 211);
        CmbStatus.EditValue = null;
        _isInitializing = false;
    }

    /// <summary>节点在流程中的显示序号（1..N），用于 Sort 为空的历史节点。</summary>
    private int GetDisplaySort(int nodeId)
    {
        var ordered = WorkflowConfigService.OrderNodes(
                _db.FlowNodes.AsNoTracking()
                    .Where(n => n.FlowId == _flowId)
                    .ToList())
            .ToList();
        var index = ordered.FindIndex(n => n.NodeId == nodeId);
        return index >= 0 ? index + 1 : 1;
    }

    private static short? DefaultId(List<SysDictionary> items, short preferred)
    {
        if (items.Count == 0) return null;
        return items.Any(i => i.DictionaryId == preferred)
            ? preferred
            : items[0].DictionaryId;
    }

    private void LoadDictionaries()
    {
        var methods = WorkflowConfigService.LoadCirculationMethods(_db)
            .Select(d => new DictItem { Id = d.DictionaryId, Name = d.Name })
            .ToList();
        CmbCirculation.ItemsSource = methods;
        CmbCirculation.DisplayMember = nameof(DictItem.Name);
        CmbCirculation.ValueMember = nameof(DictItem.Id);

        var rules = WorkflowConfigService.LoadCirculationRules(_db)
            .Select(d => new DictItem { Id = d.DictionaryId, Name = d.Name })
            .ToList();
        CmbRule.ItemsSource = rules;
        CmbRule.DisplayMember = nameof(DictItem.Name);
        CmbRule.ValueMember = nameof(DictItem.Id);

        // 状态字典随所属模块切换（与老系统 SetDataFieldData 一致）
        List<DictItem> statuses;
        if (WorkflowConfigService.IsInvoiceModule(_moduleId))
        {
            statuses = WorkflowConfigService.LoadInvoiceStates(_db)
                .Select(d => new DictItem { Id = d.DictionaryId, Name = d.Name })
                .ToList();
        }
        else
        {
            statuses = WorkflowConfigService.LoadProjectStatuses(_db)
                .Select(d => new DictItem { Id = d.ProjectDictionaryId, Name = d.Name })
                .ToList();
        }
        CmbStatus.ItemsSource = statuses;
        CmbStatus.DisplayMember = nameof(DictItem.Name);
        CmbStatus.ValueMember = nameof(DictItem.Id);
    }

    private void LoadCheckLists(
        int excludeNodeId,
        HashSet<short> checkedRoles,
        HashSet<int> checkedUsers,
        HashSet<int> checkedNextNodes)
    {
        var roles = _db.SysRoles.AsNoTracking()
            .OrderBy(r => r.Sort).ThenBy(r => r.Name).ToList();
        _roleItems = new ObservableCollection<CheckableRoleItem>(
            roles.Select(r => new CheckableRoleItem
            {
                RoleId = r.RoleId,
                Name = r.Name,
                IsChecked = checkedRoles.Contains(r.RoleId)
            }));
        LstRoles.ItemsSource = _roleItems;

        // 办理人：与老系统一致，默认只列非“终止”用户；
        // 编辑历史节点时把已选中的终止用户补回列表，避免保存时静默丢人。
        var activeUsers = _db.SysUsers.AsNoTracking()
            .Where(u => u.Status != UserStatus.Abort)
            .OrderBy(u => u.Name).ToList();
        if (checkedUsers.Count > 0)
        {
            var knownIds = activeUsers.Select(u => u.UserId).ToHashSet();
            var missingIds = checkedUsers.Where(id => !knownIds.Contains(id)).ToList();
            if (missingIds.Count > 0)
            {
                activeUsers.AddRange(_db.SysUsers.AsNoTracking()
                    .Where(u => missingIds.Contains(u.UserId))
                    .OrderBy(u => u.Name)
                    .ToList());
            }
        }
        _userItems = new ObservableCollection<CheckableUserItem>(
            activeUsers.Select(u => new CheckableUserItem
            {
                UserId = u.UserId,
                Name = u.Name,
                LoginName = u.LoginName,
                IsChecked = checkedUsers.Contains(u.UserId)
            }));
        LstUsers.ItemsSource = _userItems;

        var peers = WorkflowConfigService.OrderNodes(
                _db.FlowNodes.AsNoTracking()
                    .Where(n => n.FlowId == _flowId && n.NodeId != excludeNodeId)
                    .ToList())
            .ToList();
        _nodeItems = new ObservableCollection<CheckableNodeItem>(
            peers.Select(n => new CheckableNodeItem
            {
                NodeId = n.NodeId,
                NodeName = n.NodeName,
                IsChecked = checkedNextNodes.Contains(n.NodeId)
            }));
        LstNextNodes.ItemsSource = _nodeItems;
    }

    /// <summary>
    /// 老系统 BeginNodeCheckBox_Click：勾选起始节点时，若其他节点已占用则提示；
    /// 选择“否”回退本次勾选。
    /// </summary>
    private void ChkStart_Click(object sender, RoutedEventArgs e)
    {
        if (_isInitializing || ChkStart.IsChecked != true) return;
        var excludeNodeId = _editNode?.NodeId ?? 0;
        var other = _db.FlowNodes.AsNoTracking().FirstOrDefault(n =>
            n.FlowId == _flowId && n.NodeId != excludeNodeId && n.IsStartNode);
        if (other == null) return;
        if (MessageBox.Show($"节点【{other.NodeName}】已是起始节点，是否改为当前节点？",
                "提示", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            ChkStart.IsChecked = false;
    }

    /// <summary>
    /// 老系统 CreateNumberCheckBox_Click：勾选生成编号时，若其他节点已占用则提示；
    /// 选择“否”回退本次勾选。
    /// </summary>
    private void ChkGenerateNumber_Click(object sender, RoutedEventArgs e)
    {
        if (_isInitializing || ChkGenerateNumber.IsChecked != true) return;
        var excludeNodeId = _editNode?.NodeId ?? 0;
        var other = _db.FlowNodes.AsNoTracking().FirstOrDefault(n =>
            n.FlowId == _flowId && n.NodeId != excludeNodeId && n.IsCreateNumber == true);
        if (other == null) return;
        if (MessageBox.Show($"节点【{other.NodeName}】已是生成编号节点，是否改为当前节点？",
                "提示", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            ChkGenerateNumber.IsChecked = false;
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        var name = TxtNodeName.Text?.Trim();
        var error = WorkflowConfigService.ValidateName(name, 50);
        if (error != null)
        {
            MessageBox.Show(error, "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
            TxtNodeName.Focus();
            return;
        }

        var excludeNodeId = _editNode?.NodeId ?? 0;
        if (WorkflowConfigService.IsNodeNameDuplicate(_db, _flowId, name, excludeNodeId))
        {
            MessageBox.Show("同一流程内已存在同名节点", "提示",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            TxtNodeName.Focus();
            return;
        }

        var makeStart = ChkStart.IsChecked == true;
        var makeNumber = ChkGenerateNumber.IsChecked == true;

        if (_editNode != null)
        {
            var node = _db.FlowNodes.Find(_editNode.NodeId);
            if (node == null)
            {
                MessageBox.Show("节点已不存在，请刷新后重试", "提示");
                DialogResult = false;
                Close();
                return;
            }

            if (makeStart)
                WorkflowConfigService.ClearOtherStartNodes(_db, _flowId, node.NodeId);
            if (makeNumber)
                WorkflowConfigService.ClearOtherCreateNumberNodes(_db, _flowId, node.NodeId);

            ApplyTo(node);
            _db.SaveChanges();
        }
        else
        {
            // 新节点尚未落库：先把其他节点的标记清掉，再插入当前节点，一次保存。
            if (makeStart)
                WorkflowConfigService.ClearOtherStartNodes(_db, _flowId, 0);
            if (makeNumber)
                WorkflowConfigService.ClearOtherCreateNumberNodes(_db, _flowId, 0);

            var node = new FlowNode { FlowId = _flowId };
            ApplyTo(node);
            node.CreateTime = DateTime.Now;
            node.CreateUserId = Session.CurrentUser?.UserId;
            _db.FlowNodes.Add(node);
            _db.SaveChanges();
        }

        DialogResult = true;
        Close();
    }

    private void ApplyTo(FlowNode node)
    {
        node.NodeName = TxtNodeName.Text?.Trim();
        node.Sort = (int?)SpnOrder.Value;
        node.Roles = JoinChecked(_roleItems.Where(r => r.IsChecked).Select(r => r.RoleId));
        node.Users = JoinChecked(_userItems.Where(u => u.IsChecked).Select(u => u.UserId));
        node.NextNode = JoinChecked(_nodeItems.Where(n => n.IsChecked).Select(n => n.NodeId));

        node.CirculationMethod = ToShort(CmbCirculation.EditValue);
        node.CirculationRule = ToShort(CmbRule.EditValue);
        node.Status = ToShort(CmbStatus.EditValue);

        node.IsStartNode = ChkStart.IsChecked == true;
        node.IsCreateNumber = ChkGenerateNumber.IsChecked == true;
        node.SendEmail = ChkSendEmail.IsChecked == true;
        node.SendSms = ChkSendSms.IsChecked == true;
        node.Description = string.IsNullOrWhiteSpace(TxtDescription.Text)
            ? null : TxtDescription.Text.Trim();
    }

    private static string JoinChecked<T>(IEnumerable<T> ids)
        => string.Join(",", ids.Select(id => id.ToString()));

    private static short? ToShort(object value)
    {
        if (value == null) return null;
        // ValueMember 正常时是 short；若编辑器返回了选中项对象，则按 Id 兜底。
        if (value is DictItem item) return item.Id;
        return Convert.ToInt16(value);
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e) => Close();

    /// <summary>字典下拉项（统一项目字典与系统字典的 Id/Name 形状，供 WPF 绑定）。</summary>
    public sealed class DictItem
    {
        public short Id { get; set; }
        public string Name { get; set; }
    }

    public sealed class CheckableRoleItem : INotifyPropertyChanged
    {
        public short RoleId { get; set; }
        public string Name { get; set; }
        private bool _isChecked;
        public bool IsChecked
        {
            get => _isChecked;
            set { _isChecked = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsChecked))); }
        }
        public event PropertyChangedEventHandler PropertyChanged;
    }

    public sealed class CheckableUserItem : INotifyPropertyChanged
    {
        public int UserId { get; set; }
        public string Name { get; set; }
        public string LoginName { get; set; }
        private bool _isChecked;
        public bool IsChecked
        {
            get => _isChecked;
            set { _isChecked = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsChecked))); }
        }
        public event PropertyChangedEventHandler PropertyChanged;
    }

    public sealed class CheckableNodeItem : INotifyPropertyChanged
    {
        public int NodeId { get; set; }
        public string NodeName { get; set; }
        private bool _isChecked;
        public bool IsChecked
        {
            get => _isChecked;
            set { _isChecked = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsChecked))); }
        }
        public event PropertyChangedEventHandler PropertyChanged;
    }
}
