using DevExpress.Xpf.Core;
using QQCPA.Config;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace QQCPA.Views.ProjectManagement;

/// <summary>
/// 流程控制窗口 — 匹配老系统 FlowWindow
/// 用于启动项目流程（Start）和推进流程到下一节点（Goto）
/// </summary>
public partial class FlowWindow : DXWindow
{
    private readonly SageLightDbContext _db = new();
    private readonly string _moduleId;
    private readonly bool _isStart;
    private readonly string _transationGuid;
    private readonly int? _serviceTypeId;

    private List<FlowBaseInfo> _availableFlows = new();
    private List<FlowNode> _flowNodes = new();

    /// <summary>启动流程成功</summary>
    public bool IsSuccessStart { get; private set; }
    /// <summary>流转成功</summary>
    public bool IsSuccessGoto { get; private set; }
    /// <summary>退回成功</summary>
    public bool IsSuccessBack { get; private set; }

    public FlowWindow(string moduleId, bool isStart, string transationGuid, int? serviceTypeId)
    {
        _moduleId = moduleId;
        _isStart = isStart;
        _transationGuid = transationGuid;
        _serviceTypeId = serviceTypeId;
        InitializeComponent();
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        LoadFlowHistory();

        if (_isStart)
        {
            // 启动模式：选择流程 → 确认后从起始节点启动
            TitleText.Text = "启动项目流程";
            ConfirmButton.Content = "确认启动";
            FlowSelectPanel.Visibility = Visibility.Visible;
            GotoInfoPanel.Visibility = Visibility.Collapsed;
            LoadAvailableFlows();
        }
        else
        {
            // 流转模式：显示当前节点 → 选择下一节点 → 确认后推进
            TitleText.Text = "项目流程流转";
            ConfirmButton.Content = "确认流转";
            FlowSelectPanel.Visibility = Visibility.Collapsed;
            GotoInfoPanel.Visibility = Visibility.Visible;
            LoadCurrentFlowInfo();
        }
    }

    #region 启动模式

    private void LoadAvailableFlows()
    {
        try
        {
            // 匹配老系统：根据模块ID查找对应的表单类型，再获取可用流程
            var formTypeIds = _db.FlowFormTypes
                .Where(ft => ft.ModuleId == _moduleId)
                .Select(ft => ft.FormTypeId)
                .ToList();

            // 如果通过模块ID找不到，尝试通过服务类型ID查找
            if (formTypeIds.Count == 0 && _serviceTypeId.HasValue)
            {
                formTypeIds = _db.FlowFormTypes
                    .Where(ft => ft.ServiceTypeId == _serviceTypeId.Value)
                    .Select(ft => ft.FormTypeId)
                    .ToList();
            }

            if (formTypeIds.Count == 0)
            {
                // 兜底：查找所有可用流程
                _availableFlows = _db.FlowBaseInfos
                    .Where(f => f.Flag == true || f.Flag == null)
                    .OrderBy(f => f.FlowName)
                    .ToList();
            }
            else
            {
                _availableFlows = _db.FlowBaseInfos
                    .Where(f => formTypeIds.Contains(f.FormTypeId)
                             && (f.Flag == true || f.Flag == null))
                    .OrderBy(f => f.FlowName)
                    .ToList();
            }

            if (_availableFlows.Count == 0)
            {
                MessageBox.Show("未找到可用的流程。请联系管理员配置流程。",
                    "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                ConfirmButton.IsEnabled = false;
                return;
            }

            FlowComboBox.ItemsSource = _availableFlows;
            FlowComboBox.SelectedIndex = 0;

            // 选择流程后更新起始节点显示
            FlowComboBox.EditValueChanged += (s, ev) =>
            {
                var selectedFlowId = FlowComboBox.EditValue as int?;
                if (selectedFlowId.HasValue)
                {
                    var startNode = _db.FlowNodes
                        .FirstOrDefault(n => n.FlowId == selectedFlowId.Value && n.IsStartNode);
                    StartNodeText.Text = startNode?.NodeName ?? "（未找到起始节点）";
                }
            };

            // 初始显示第一个流程的起始节点
            if (FlowComboBox.SelectedItem is FlowBaseInfo firstFlow)
            {
                var startNode = _db.FlowNodes
                    .FirstOrDefault(n => n.FlowId == firstFlow.FlowId && n.IsStartNode);
                StartNodeText.Text = startNode?.NodeName ?? "（未找到起始节点）";
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show($"加载流程列表失败: {ex.Message}", "错误",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    #endregion

    #region 流转模式

    private void LoadCurrentFlowInfo()
    {
        try
        {
            // 查找当前流程处理记录
            var currentTrans = _db.FlowDealTransations
                .FirstOrDefault(t => t.TransationGuid == _transationGuid && t.IsCurrentDeal);

            if (currentTrans == null)
            {
                MessageBox.Show("未找到当前流程处理记录，流程可能已结束。",
                    "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                ConfirmButton.IsEnabled = false;
                return;
            }

            // 显示当前流程和节点信息
            var flow = _db.FlowBaseInfos.Find(currentTrans.FlowId);
            var currentNode = _db.FlowNodes.Find(currentTrans.NodeId);

            CurrentFlowText.Text = flow?.FlowName ?? $"流程{currentTrans.FlowId}";
            CurrentNodeText.Text = currentNode?.NodeName ?? $"节点{currentTrans.NodeId}";

            // 解析当前待处理人
            var dealUsers = ResolveUserNames(currentTrans.ToDoUser);
            DealUserText.Text = dealUsers;

            // 加载下一节点选项（从当前节点的 NextNode 中获取）
            LoadNextNodes(currentNode, currentTrans);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"加载流程信息失败: {ex.Message}", "错误",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void LoadNextNodes(FlowNode? currentNode, FlowDealTransation currentTrans)
    {
        var nextNodeList = new List<FlowNode>();

        if (currentNode != null && !string.IsNullOrEmpty(currentNode.NextNode))
        {
            // NextNode 可能是逗号分隔的多个节点ID
            var nextIds = currentNode.NextNode
                .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(s => int.TryParse(s.Trim(), out var id) ? id : (int?)null)
                .Where(id => id.HasValue)
                .Select(id => id!.Value)
                .ToList();

            if (nextIds.Count > 0)
            {
                nextNodeList = _db.FlowNodes
                    .Where(n => nextIds.Contains(n.NodeId))
                    .OrderBy(n => n.Sort)
                    .ToList();
            }
        }

        if (nextNodeList.Count == 0)
        {
            // 没有下一节点：可能允许"结束流程"或"退回"
            NextNodeComboBox.IsEnabled = false;
            NextNodeComboBox.EditValue = null;
            NextNodeComboBox.ToolTip = "流程已完成，无可选下一节点。可点击「确认流转」结束流程。";
        }
        else
        {
            NextNodeComboBox.ItemsSource = nextNodeList;
            NextNodeComboBox.SelectedIndex = 0;

            // 选择节点后更新处理人显示
            NextNodeComboBox.EditValueChanged += (s, ev) =>
            {
                var selectedNodeId = NextNodeComboBox.EditValue as int?;
                if (selectedNodeId.HasValue)
                {
                    var node = nextNodeList.FirstOrDefault(n => n.NodeId == selectedNodeId.Value);
                    DealUserText.Text = ResolveNodeDealUsers(node);
                }
            };

            // 初始显示第一个节点的处理人
            DealUserText.Text = ResolveNodeDealUsers(nextNodeList[0]);
        }
    }

    /// <summary>
    /// 解析节点的处理用户（从节点的 Roles 和 Users 字段）
    /// </summary>
    private string ResolveNodeDealUsers(FlowNode? node)
    {
        if (node == null) return "";

        var names = new List<string>();

        // 从 Users 字段直接获取
        if (!string.IsNullOrEmpty(node.Users))
        {
            var userIds = node.Users.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var uid in userIds)
            {
                if (int.TryParse(uid.Trim(), out var userId))
                {
                    var user = _db.SysUsers.Find(userId);
                    if (user != null) names.Add(user.Name);
                }
            }
        }

        // 从 Roles 字段获取（角色对应的用户）
        if (!string.IsNullOrEmpty(node.Roles))
        {
            var roleIds = node.Roles.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var rid in roleIds)
            {
                if (short.TryParse(rid.Trim(), out var roleId))
                {
                    var userNames = _db.SysUserRoles
                        .Where(ur => ur.RoleId == roleId)
                        .Select(ur => ur.User.Name)
                        .ToList();
                    foreach (var name in userNames)
                    {
                        if (!names.Contains(name)) names.Add(name);
                    }
                }
            }
        }

        return names.Count > 0 ? string.Join(", ", names) : "（未指定处理人）";
    }

    private string ResolveUserNames(string? userIdsStr)
    {
        if (string.IsNullOrEmpty(userIdsStr)) return "";
        var names = new List<string>();
        var parts = userIdsStr.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
        foreach (var part in parts)
        {
            if (int.TryParse(part.Trim(), out var userId))
            {
                var user = _db.SysUsers.Find(userId);
                if (user != null) names.Add(user.Name);
            }
        }
        return names.Count > 0 ? string.Join(", ", names) : userIdsStr;
    }

    #endregion

    #region 流程历史

    private void LoadFlowHistory()
    {
        try
        {
            var transations = _db.FlowDealTransations
                .Where(t => t.TransationGuid == _transationGuid)
                .OrderBy(t => t.CreateTime)
                .ToList();

            var historyItems = transations.Select(t =>
            {
                var node = t.Node ?? _db.FlowNodes.Find(t.NodeId);
                var opinion = _db.FlowOpinions
                    .Where(o => o.TransationId == t.TransationId)
                    .Select(o => o.Opinion)
                    .FirstOrDefault() ?? "";

                return new FlowHistoryItem
                {
                    NodeName = node?.NodeName ?? $"节点{t.NodeId}",
                    DealUser = ResolveUserNames(t.DealUser),
                    CompleteTimeText = t.CompleteTime?.ToString("yyyy-MM-dd HH:mm:ss") ?? "",
                    Opinion = opinion
                };
            }).ToList();

            FlowHistoryGrid.ItemsSource = historyItems;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"加载流程历史失败: {ex.Message}");
        }
    }

    #endregion

    #region 确认/取消

    private void ConfirmButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isStart)
            ExecuteStart();
        else
            ExecuteGoto();
    }

    private void ExecuteStart()
    {
        try
        {
            var selectedFlowId = FlowComboBox.EditValue as int?;
            if (!selectedFlowId.HasValue)
            {
                MessageBox.Show("请选择要启动的流程。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var startNode = _db.FlowNodes
                .FirstOrDefault(n => n.FlowId == selectedFlowId.Value && n.IsStartNode);

            if (startNode == null)
            {
                MessageBox.Show("所选流程没有配置起始节点，请联系管理员。",
                    "错误", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            // 创建第一条流程处理记录
            var dealUser = ResolveNodeDealUsers(startNode);

            var transation = new FlowDealTransation
            {
                TransationGuid = _transationGuid,
                FlowId = selectedFlowId.Value,
                NodeId = startNode.NodeId,
                IsCurrentDeal = true,
                DealFlag = 0,
                DealUser = "",
                ToDoUser = string.Join(",", GetNodeDealUserIds(startNode)),
                CreateTime = DateTime.Now,
                CreateUserId = Session.CurrentUser?.UserId
            };

            _db.FlowDealTransations.Add(transation);

            // 如果有处理意见，保存
            var opinion = OpinionText.Text?.Trim();
            if (!string.IsNullOrEmpty(opinion))
            {
                _db.FlowOpinions.Add(new FlowOpinion
                {
                    TransationId = transation.TransationId,
                    Opinion = opinion,
                    CreateTime = DateTime.Now,
                    UserId = Session.CurrentUser?.UserId
                });
            }

            _db.SaveChanges();
            IsSuccessStart = true;
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"启动流程失败: {ex.Message}", "错误",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ExecuteGoto()
    {
        try
        {
            var currentTrans = _db.FlowDealTransations
                .FirstOrDefault(t => t.TransationGuid == _transationGuid && t.IsCurrentDeal);

            if (currentTrans == null)
            {
                MessageBox.Show("未找到当前流程处理记录。", "错误",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            var currentNode = _db.FlowNodes.Find(currentTrans.NodeId);
            var currentUserId = Session.CurrentUser?.UserId.ToString() ?? "";

            // 记录当前用户已处理
            var existingDealUsers = currentTrans.DealUser ?? "";
            if (!existingDealUsers.Contains(currentUserId))
            {
                currentTrans.DealUser = string.IsNullOrEmpty(existingDealUsers)
                    ? currentUserId
                    : existingDealUsers + "," + currentUserId;
            }
            currentTrans.DealFlag++;
            currentTrans.CompleteTime = DateTime.Now;

            // 保存处理意见
            var opinion = OpinionText.Text?.Trim();
            if (!string.IsNullOrEmpty(opinion))
            {
                _db.FlowOpinions.Add(new FlowOpinion
                {
                    TransationId = currentTrans.TransationId,
                    Opinion = opinion,
                    CreateTime = DateTime.Now,
                    UserId = Session.CurrentUser?.UserId
                });
            }

            // 查找下一节点
            var nextNodeId = NextNodeComboBox.EditValue as int?;
            if (nextNodeId.HasValue && nextNodeId.Value > 0)
            {
                // 有下一节点：完成当前记录，创建新记录
                currentTrans.IsCurrentDeal = false;

                var nextNode = _db.FlowNodes.Find(nextNodeId.Value);
                var newTrans = new FlowDealTransation
                {
                    TransationGuid = _transationGuid,
                    FlowId = currentTrans.FlowId,
                    NodeId = nextNodeId.Value,
                    PreviousTransationId = currentTrans.TransationId,
                    IsCurrentDeal = true,
                    DealFlag = 0,
                    DealUser = "",
                    ToDoUser = string.Join(",", GetNodeDealUserIds(nextNode)),
                    CreateTime = DateTime.Now,
                    CreateUserId = Session.CurrentUser?.UserId
                };
                _db.FlowDealTransations.Add(newTrans);
            }
            else
            {
                // 无下一节点：流程结束
                currentTrans.IsCurrentDeal = false;
            }

            _db.SaveChanges();
            IsSuccessGoto = true;
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"流转失败: {ex.Message}", "错误",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>
    /// 获取节点的处理用户ID列表
    /// </summary>
    private List<string> GetNodeDealUserIds(FlowNode? node)
    {
        var userIds = new List<string>();

        if (node == null) return userIds;

        // 从 Users 字段直接获取
        if (!string.IsNullOrEmpty(node.Users))
        {
            userIds.AddRange(node.Users.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(u => u.Trim()));
        }

        // 从 Roles 字段获取角色对应的用户
        if (!string.IsNullOrEmpty(node.Roles))
        {
            var roleIds = node.Roles.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(r => short.TryParse(r.Trim(), out var id) ? id : (short?)null)
                .Where(id => id.HasValue)
                .Select(id => id!.Value)
                .ToList();

            var roleUserIds = _db.SysUserRoles
                .Where(ur => roleIds.Contains(ur.RoleId))
                .Select(ur => ur.UserId.ToString())
                .Distinct()
                .ToList();

            foreach (var uid in roleUserIds)
            {
                if (!userIds.Contains(uid))
                    userIds.Add(uid);
            }
        }

        return userIds;
    }

    private void CancelBtn_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    #endregion
}

/// <summary>
/// 流程历史显示项
/// </summary>
public class FlowHistoryItem
{
    public string NodeName { get; set; } = "";
    public string DealUser { get; set; } = "";
    public string CompleteTimeText { get; set; } = "";
    public string Opinion { get; set; } = "";
}
