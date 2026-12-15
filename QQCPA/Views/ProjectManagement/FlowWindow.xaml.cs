using DevExpress.Xpf.Core;
using Microsoft.EntityFrameworkCore;
using QQCPA.Config;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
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
    private readonly string _businessName;

    private List<FlowBaseInfo> _availableFlows = new();
    private List<FlowNode> _flowNodes = new();

    /// <summary>启动流程成功</summary>
    public bool IsSuccessStart { get; private set; }
    /// <summary>流转成功</summary>
    public bool IsSuccessGoto { get; private set; }
    /// <summary>退回成功</summary>
    public bool IsSuccessBack { get; private set; }

    public FlowWindow(string moduleId, bool isStart, string transationGuid,
        int? serviceTypeId, string businessName = "项目")
    {
        _moduleId = moduleId;
        _isStart = isStart;
        _transationGuid = transationGuid;
        _serviceTypeId = serviceTypeId;
        _businessName = string.IsNullOrWhiteSpace(businessName) ? "项目" : businessName;
        InitializeComponent();
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        LoadFlowHistory();

        if (_isStart)
        {
            // 启动模式：选择流程 → 确认后从起始节点启动
            TitleText.Text = $"启动{_businessName}流程";
            ConfirmButton.Content = "确认启动";
            BackButton.Visibility = Visibility.Collapsed;
            FlowSelectPanel.Visibility = Visibility.Visible;
            GotoInfoPanel.Visibility = Visibility.Collapsed;
            LoadAvailableFlows();
        }
        else
        {
            // 流转模式：显示当前节点 → 选择下一节点 → 确认后推进
            TitleText.Text = $"{_businessName}流程流转";
            ConfirmButton.Content = "确认流转";
            BackButton.Visibility = Visibility.Visible;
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
            // 模块 → 服务类型逐级收窄；不再兜底成系统全部流程。
            _availableFlows = FlowCandidateService.Resolve(_db, _moduleId, _serviceTypeId);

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
                    // 不能用 TransationId：此时主键还是 0，会撞 FK_Flow_Opinion_Flow_DealTransation。
                    // 挂导航属性让 EF 先插流程行，再回填外键。
                    Transation = transation,
                    Opinion = opinion,
                    CreateTime = DateTime.Now,
                    UserId = Session.CurrentUser?.UserId
                });
            }

            _db.SaveChanges();

            // 同步业务记录状态（等价老系统 spSetRecordStatus：节点状态 → Proj_BaseInfo / Proj_SignReport / Fina_Invoice）
            SyncRecordStatus(selectedFlowId.Value, startNode.NodeId, _transationGuid);
            _db.SaveChanges();

            GenerateNumbersIfNeeded(startNode);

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
            FlowNode? enteredNode = null;
            if (nextNodeId.HasValue && nextNodeId.Value > 0)
            {
                // 有下一节点：完成当前记录，创建新记录
                currentTrans.IsCurrentDeal = false;

                enteredNode = _db.FlowNodes.Find(nextNodeId.Value);
                var newTrans = new FlowDealTransation
                {
                    TransationGuid = _transationGuid,
                    FlowId = currentTrans.FlowId,
                    NodeId = nextNodeId.Value,
                    PreviousTransationId = currentTrans.TransationId,
                    IsCurrentDeal = true,
                    DealFlag = 0,
                    DealUser = "",
                    ToDoUser = string.Join(",", GetNodeDealUserIds(enteredNode)),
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

            // 同步业务记录状态（等价老系统 spSetRecordStatus）
            SyncRecordStatus(currentTrans.FlowId, nextNodeId ?? currentNode?.NodeId, _transationGuid);
            _db.SaveChanges();

            // 流转到流程结束（无下一节点）时完成发票冲销：原票置已冲销并生成负数红字发票。
            // 冲销流程节点 Status 全为 NULL（SyncRecordStatus 不会写回状态），因此结束时须像
            // 服务端 InvoiceReversalFlowService.OnFlowEndedAsync 一样先把冲销单置为完成 251；
            // CompleteReversal 以状态 251 作为完成判据。
            // 只放在流转的结束分支；ExecuteStart / ExecuteBack 不触发。
            if ((!nextNodeId.HasValue || nextNodeId.Value <= 0) &&
                string.Equals(_moduleId, WorkflowConfigService.ReversalFormTypeModuleId, StringComparison.OrdinalIgnoreCase))
            {
                var reversal = _db.FinaInvoiceReversals
                    .FirstOrDefault(r => r.TransationGuid == _transationGuid);
                if (reversal != null && reversal.Status != InvoiceStatusService.Completed)
                {
                    reversal.Status = InvoiceStatusService.Completed;
                    _db.SaveChanges();
                }
                InvoiceReversalService.CompleteReversal(_db, _transationGuid);
            }

            GenerateNumbersIfNeeded(enteredNode);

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

    #region 退回上一步（复刻老系统 FlowDomainService.GoBackToLastStep / spBackToLastStep）

    private void BackButton_Click(object sender, RoutedEventArgs e)
    {
        ExecuteBack();
    }

    /// <summary>
    /// 退回上一步：把当前节点还原为上一节点处理状态，并记录退回意见。
    /// 对应老系统 spBackToLastStep：新增一条复制上一节点的当前记录，原当前记录完成并置为非当前。
    /// </summary>
    private void ExecuteBack()
    {
        try
        {
            var currentTrans = _db.FlowDealTransations
                .FirstOrDefault(t => t.TransationGuid == _transationGuid && t.IsCurrentDeal);

            if (currentTrans == null)
            {
                MessageBox.Show("未找到当前流程处理记录。", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            if (currentTrans.PreviousTransationId == null)
            {
                MessageBox.Show("当前已是流程第一步，无法退回。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var prevTrans = _db.FlowDealTransations.Find(currentTrans.PreviousTransationId.Value);
            if (prevTrans == null)
            {
                MessageBox.Show("未找到上一步处理记录。", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            var currentUserId = Session.CurrentUser?.UserId;

            // 1) 新增一条当前记录：复制上一节点的处理数据，处理人回到上一节点办理人（先保存以获得 TransationId）
            var backTrans = new FlowDealTransation
            {
                TransationGuid = _transationGuid,
                FlowId = currentTrans.FlowId,
                NodeId = prevTrans.NodeId,
                PreviousTransationId = prevTrans.PreviousTransationId,
                CompleteTime = null,
                Reader = prevTrans.Reader,
                ToDoUser = prevTrans.DealUser,
                IsCurrentDeal = true,
                DealFlag = prevTrans.DealFlag,
                DealUser = currentUserId?.ToString() ?? "",
                CreateTime = DateTime.Now,
                CreateUserId = currentUserId
            };
            _db.FlowDealTransations.Add(backTrans);
            _db.SaveChanges();

            // 2) 记录退回意见
            var opinion = OpinionText.Text?.Trim();
            if (!string.IsNullOrEmpty(opinion))
            {
                _db.FlowOpinions.Add(new FlowOpinion
                {
                    TransationId = backTrans.TransationId,
                    Opinion = opinion,
                    CreateTime = DateTime.Now,
                    UserId = currentUserId
                });
            }

            // 3) 原当前记录完成并置为非当前（等价 SP 的 update 分支）
            currentTrans.CompleteTime = DateTime.Now;
            currentTrans.Reader = FilterUser(currentTrans.Reader, currentUserId);
            currentTrans.ToDoUser = "";
            currentTrans.IsCurrentDeal = false;
            currentTrans.DealFlag = 1;
            currentTrans.DealUser = currentUserId?.ToString() ?? "";

            _db.SaveChanges();

            // 4) 同步业务记录状态（等价 spSetRecordStatus）
            SyncRecordStatus(currentTrans.FlowId, backTrans.NodeId ?? prevTrans.NodeId, _transationGuid);
            _db.SaveChanges();

            IsSuccessBack = true;
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"退回失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>过滤已处理的用户ID（等价老系统 dbo.F_FilterUserID）</summary>
    private static string FilterUser(string? reader, int? userId)
    {
        if (string.IsNullOrEmpty(reader) || userId == null) return reader ?? "";
        var parts = reader.Split(new[] { ",", "，" }, StringSplitOptions.RemoveEmptyEntries)
            .Select(p => p.Trim())
            .Where(p => p != userId.Value.ToString())
            .ToList();
        return string.Join(",", parts);
    }

    /// <summary>
    /// 同步业务记录状态（复刻老系统 spSetRecordStatus）：
    ///   Flow_FormType.ModuleID = 003002001 → Proj_BaseInfo.Status
    ///   Flow_FormType.ModuleID = 003002003 → Proj_SignReport.Status
    ///   Flow_FormType.ModuleID = 004003001 → Fina_Invoice.Status
    ///   Flow_FormType.ModuleID = 004005001 → Fina_InvoiceReversal.Status
    /// 节点状态取自 Flow_Node.Status。
    /// </summary>
    private void SyncRecordStatus(int? flowId, int? nodeId, string transationGuid)
    {
        if (nodeId == null || string.IsNullOrEmpty(transationGuid)) return;

        var node = _db.FlowNodes.Find(nodeId.Value);
        if (node?.Status == null) return;

        var flowBase = _db.FlowBaseInfos.Include(f => f.FormType).FirstOrDefault(f => f.FlowId == flowId);
        var moduleId = flowBase?.FormType?.ModuleId;
        if (string.IsNullOrEmpty(moduleId)) return;

        var status = node.Status.Value;
        switch (moduleId)
        {
            case "003002001": // 项目基本信息
                var proj = _db.ProjBaseInfos.FirstOrDefault(p => p.TransationGuid == transationGuid);
                if (proj != null) proj.Status = status;
                break;
            case "003002003": // 项目报告信息
                var sign = _db.ProjSignReports.FirstOrDefault(s => s.TransationGuid == transationGuid);
                if (sign != null) sign.Status = status;
                break;
            // 项目报告：Flow_FormType(项目报告流程表单).ModuleID = 003007；
            // 003002002 是 Sys_Module 的权限子模块，兼容历史配置一并识别。
            case "003007":
            case "003002002":
                ReportFlowService.ApplyStatus(_db, transationGuid, status);
                break;
            case "004003001": // 发票信息
                var invoice = _db.FinaInvoices.FirstOrDefault(i => i.TransationGuid == transationGuid);
                if (invoice != null) invoice.Status = status;
                break;
            case WorkflowConfigService.ReversalFormTypeModuleId: // 发票冲销
                var reversal = _db.FinaInvoiceReversals.FirstOrDefault(r => r.TransationGuid == transationGuid);
                if (reversal != null) reversal.Status = status;
                break;
        }
    }

    /// <summary>只有进入 isCreateNumber 节点的流转才生成编号。</summary>
    public static bool ShouldGenerateNumberForNode(FlowNode? node)
        => node?.IsCreateNumber == true;

    private void GenerateNumbersIfNeeded(FlowNode? node)
    {
        if (!ShouldGenerateNumberForNode(node)) return;

        // 编号生成只属于项目流程；发票等模块即使节点误配了“生成编号”也不应调用项目编号服务。
        if (WorkflowConfigService.IsInvoiceModule(_moduleId)) return;

        var result = ProjectNumberService.GenerateForProjectByTransationGuid(_transationGuid);
        if (!result.Success && !string.IsNullOrWhiteSpace(result.ErrorMessage))
        {
            MessageBox.Show(result.ErrorMessage, "编号生成",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    #endregion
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
