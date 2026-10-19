using System;
using System.Linq;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 工作流页面 UI 冒烟：渲染 + 两个编辑窗口能被正常构造（运行时 XAML/字典绑定无异常）。
///
/// DevExpress 复杂编辑器的输入/保存仍无法被 UIA 稳定驱动，
/// 数据写入与规则校验由 WorkflowCrudTests / WorkflowConfigRulesTests 后端直测承担。
/// </summary>
[Collection("QQCPA App")]
public class WorkflowUiSmokeTests
{
    private readonly AppFixture _fx;
    private readonly ITestOutputHelper _out;

    public WorkflowUiSmokeTests(AppFixture fx, ITestOutputHelper output)
    {
        _fx = fx;
        _out = output;
    }

    private void RequireLogin()
        => Assert.True(_fx.LoginSucceeded, $"前置登录失败：{_fx.LaunchError}");

    [Fact(DisplayName = "TC-WFUI-01 表单类型/流程编辑窗口可正常打开渲染")]
    public void TC_WFUI_01_EditWindowsRender()
    {
        RequireLogin();
        var pageWin = TestNavigator.OpenSystemSubPage(_fx, "BtnWorkflow", "流程配置", _out);
        Assert.True(pageWin != null, "未能打开「流程配置」页面");
        try
        {
            // 新增表单类型 → 表单类型编辑窗口
            var addFormType = UiHelpers.FindById(pageWin!, "CreateFormTypeButton",
                                 System.TimeSpan.FromSeconds(10))
                             ?? UiHelpers.FindByNameAndType(
                                 pageWin!, "新增表单类型", ControlType.Button, System.TimeSpan.FromSeconds(5));
            Assert.True(addFormType != null, "未找到「新增表单类型」按钮");
            addFormType!.AsButton().Invoke();

            var typeWin = UiHelpers.FindWindowAnywhere(
                _fx.App, _fx.Automation, "表单类型编辑", System.TimeSpan.FromSeconds(15));
            Assert.True(typeWin != null, "「表单类型编辑」窗口未打开");
            Assert.True(typeWin!.FindFirstDescendant(cf => cf.ByControlType(ControlType.Edit)) != null,
                "「表单类型编辑」窗口未渲染输入控件");
            UiHelpers.Capture(typeWin, "TC-WFUI-01_formtype");
            typeWin.Close();
            UiHelpers.Sleep(300);

            // 新增流程 → 流程编辑窗口
            var addFlow = UiHelpers.FindById(pageWin!, "CreateFlowButton",
                             System.TimeSpan.FromSeconds(10))
                         ?? UiHelpers.FindByNameAndType(
                             pageWin!, "新增流程", ControlType.Button, System.TimeSpan.FromSeconds(5));
            Assert.True(addFlow != null, "未找到「新增流程」按钮");
            addFlow!.AsButton().Invoke();

            var flowWin = UiHelpers.FindWindowAnywhere(
                _fx.App, _fx.Automation, "流程编辑", System.TimeSpan.FromSeconds(15));
            Assert.True(flowWin != null, "「流程编辑」窗口未打开");
            Assert.True(flowWin!.FindFirstDescendant(cf => cf.ByControlType(ControlType.Edit)) != null,
                "「流程编辑」窗口未渲染输入控件");
            UiHelpers.Capture(flowWin, "TC-WFUI-01_flow");
            flowWin.Close();
            _out.WriteLine("表单类型编辑 / 流程编辑窗口均正常打开渲染 ✓");
        }
        finally
        {
            try { pageWin!.Close(); } catch { }
            UiHelpers.Sleep(300);
        }
    }

    [Fact(DisplayName = "TC-WFUI-02 流程 → 节点配置 → 新增节点窗口完整可达")]
    public void TC_WFUI_02_NodeConfigReachable()
    {
        RequireLogin();
        // 测试进程直连数据库前先初始化连接串（与 BackendSession 同一路径）
        var user = BackendSession.LoginAsTestUser();

        // 页面打开后聚焦第一行表单类型（按 FormTypeName 排序）；在后台为它建一个临时流程，
        // 刷新页面后该流程会出现在下方列表并自动聚焦，从而可以点击「配置节点」。
        int flowId = 0;
        int nodeId = 0;
        var flowName = "A_UITW_UI_" + Guid.NewGuid().ToString("N")[..6];
        try
        {
            using (var db = new SageLightDbContext())
            {
                var formTypeId = db.FlowFormTypes.AsNoTracking()
                    .OrderBy(f => f.FormTypeName)
                    .Select(f => f.FormTypeId)
                    .First();

                var flow = new FlowBaseInfo
                {
                    FormTypeId = formTypeId, FlowName = flowName, Version = 1,
                    CreateTime = DateTime.Now, CreateUserId = user.UserId
                };
                db.FlowBaseInfos.Add(flow);
                db.SaveChanges();
                flowId = flow.FlowId;

                var node = new FlowNode
                {
                    FlowId = flowId, NodeName = "A_UITW_起始", Sort = 1,
                    IsStartNode = true, IsCreateNumber = true,
                    CirculationMethod = 215, CirculationRule = 211,
                    CreateTime = DateTime.Now, CreateUserId = user.UserId
                };
                db.FlowNodes.Add(node);
                db.SaveChanges();
                nodeId = node.NodeId;
            }
            _out.WriteLine($"后台准备：流程 FlowID={flowId}, 起始节点 NodeID={nodeId}");

            var pageWin = TestNavigator.OpenSystemSubPage(_fx, "BtnWorkflow", "流程配置", _out);
            Assert.True(pageWin != null, "未能打开「流程配置」页面");
            try
            {
                // 刷新，让刚插入的流程出现在下方列表（页面会保持当前表单类型选中）
                var refresh = UiHelpers.FindById(pageWin!, "RefreshButton", TimeSpan.FromSeconds(10));
                Assert.True(refresh != null, "未找到「刷新」按钮");
                refresh!.AsButton().Invoke();
                UiHelpers.Sleep(800);

                var nodeButton = UiHelpers.FindById(pageWin!, "NodeButton", TimeSpan.FromSeconds(10));
                Assert.True(nodeButton != null, "未找到「配置节点」按钮");
                Assert.True(nodeButton!.IsEnabled, "「配置节点」应可用（临时流程已聚焦）");
                nodeButton.AsButton().Invoke();

                var nodeWin = UiHelpers.FindWindowAnywhere(
                    _fx.App, _fx.Automation, "节点配置", TimeSpan.FromSeconds(15));
                Assert.True(nodeWin != null, "「节点配置」窗口未打开");
                try
                {
                    // 节点表格应渲染（至少表头/行）
                    var grid = UiHelpers.Poll(() =>
                        nodeWin!.FindFirstDescendant(cf => cf.ByControlType(ControlType.DataGrid))
                        ?? nodeWin!.FindFirstDescendant(cf => cf.ByControlType(ControlType.Table)),
                        TimeSpan.FromSeconds(15));
                    Assert.True(grid != null, "节点配置页未渲染节点表格");
                    UiHelpers.Capture(nodeWin!, "TC-WFUI-02_nodes");

                    var addNode = UiHelpers.FindById(nodeWin!, "BtnAdd", TimeSpan.FromSeconds(10));
                    Assert.True(addNode != null, "未找到「新增节点」按钮");
                    addNode!.AsButton().Invoke();

                    var editWin = UiHelpers.FindWindowAnywhere(
                        _fx.App, _fx.Automation, "流程节点编辑", TimeSpan.FromSeconds(15));
                    Assert.True(editWin != null, "「流程节点编辑」窗口未打开");
                    Assert.True(editWin!.FindFirstDescendant(cf => cf.ByControlType(ControlType.Edit)) != null,
                        "「流程节点编辑」窗口未渲染输入控件");
                    UiHelpers.Capture(editWin, "TC-WFUI-02_nodeedit");
                    editWin.Close();
                    _out.WriteLine("流程 → 节点配置 → 新增节点窗口均正常打开渲染 ✓");
                }
                finally
                {
                    try { nodeWin!.Close(); } catch { }
                }
            }
            finally
            {
                try { pageWin!.Close(); } catch { }
                UiHelpers.Sleep(300);
            }
        }
        finally
        {
            // 清理临时流程/节点（表单类型是真实数据，不动）
            try
            {
                using var db = new SageLightDbContext();
                if (nodeId > 0)
                {
                    var n = db.FlowNodes.Find(nodeId);
                    if (n != null) db.FlowNodes.Remove(n);
                }
                if (flowId > 0)
                {
                    foreach (var n in db.FlowNodes.Where(x => x.FlowId == flowId).ToList())
                        db.FlowNodes.Remove(n);
                    var f = db.FlowBaseInfos.Find(flowId);
                    if (f != null) db.FlowBaseInfos.Remove(f);
                }
                db.SaveChanges();
            }
            catch (Exception ex)
            {
                _out.WriteLine($"清理临时流程失败：{ex.Message}");
            }
        }
    }

    [Fact(DisplayName = "TC-WFUI-03 纯 UIA 填写节点名称并保存落库")]
    public void TC_WFUI_03_SaveNodeViaUi()
    {
        RequireLogin();
        var user = BackendSession.LoginAsTestUser();

        int flowId = 0;
        var flowName = "A_UITW_SAVE_" + Guid.NewGuid().ToString("N")[..6];
        var nodeName = "UI_SAVE_" + Guid.NewGuid().ToString("N")[..8];
        try
        {
            // 1) 后台准备：表单类型 → 流程 → 一个起始节点
            using (var db = new SageLightDbContext())
            {
                var formTypeId = db.FlowFormTypes.AsNoTracking()
                    .OrderBy(f => f.FormTypeName)
                    .Select(f => f.FormTypeId)
                    .First();
                var flow = new FlowBaseInfo
                {
                    FormTypeId = formTypeId, FlowName = flowName, Version = 1,
                    CreateTime = DateTime.Now, CreateUserId = user.UserId
                };
                db.FlowBaseInfos.Add(flow);
                db.SaveChanges();
                flowId = flow.FlowId;

                db.FlowNodes.Add(new FlowNode
                {
                    FlowId = flowId, NodeName = "A_UITW_起始", Sort = 1,
                    IsStartNode = true, IsCreateNumber = true,
                    CirculationMethod = 215, CirculationRule = 211,
                    CreateTime = DateTime.Now, CreateUserId = user.UserId
                });
                db.SaveChanges();
            }
            _out.WriteLine($"后台准备：FlowID={flowId}, 待新增节点={nodeName}");

            var pageWin = TestNavigator.OpenSystemSubPage(_fx, "BtnWorkflow", "流程配置", _out);
            Assert.True(pageWin != null, "未能打开「流程配置」页面");
            try
            {
                // 2) 刷新 → 配置节点 → 新增节点
                var refresh = UiHelpers.FindById(pageWin!, "RefreshButton", TimeSpan.FromSeconds(10));
                Assert.True(refresh != null, "未找到「刷新」按钮");
                refresh!.AsButton().Invoke();
                UiHelpers.Sleep(800);

                var nodeButton = UiHelpers.FindById(pageWin!, "NodeButton", TimeSpan.FromSeconds(10));
                Assert.True(nodeButton != null && nodeButton.IsEnabled, "「配置节点」不可用");
                nodeButton!.AsButton().Invoke();

                var nodeWin = UiHelpers.FindWindowAnywhere(
                    _fx.App, _fx.Automation, "节点配置", TimeSpan.FromSeconds(15));
                Assert.True(nodeWin != null, "「节点配置」窗口未打开");
                try
                {
                    var addNode = UiHelpers.FindById(nodeWin!, "BtnAdd", TimeSpan.FromSeconds(10));
                    Assert.True(addNode != null, "未找到「新增节点」按钮");
                    addNode!.AsButton().Invoke();

                    var editWin = UiHelpers.FindWindowAnywhere(
                        _fx.App, _fx.Automation, "流程节点编辑", TimeSpan.FromSeconds(15));
                    Assert.True(editWin != null, "「流程节点编辑」窗口未打开");

                    // 3) UIA 写入节点名称（优先 ValuePattern，不依赖合成键盘）
                    var nameEdit = UiHelpers.FindById(editWin!, "TxtNodeName", TimeSpan.FromSeconds(10))
                                   ?? UiHelpers.FindByType(editWin!, ControlType.Edit, TimeSpan.FromSeconds(5));
                    Assert.True(nameEdit != null, "未找到节点名称输入框");
                    Assert.True(UiHelpers.SetTextSafe(nameEdit!, nodeName), "无法写入节点名称");

                    // 4) UIA 点击保存（InvokePattern，回退鼠标 Click）
                    var save = UiHelpers.FindById(editWin!, "BtnSave", TimeSpan.FromSeconds(5))
                               ?? UiHelpers.FindByNameAndType(editWin!, "保存", ControlType.Button,
                                   TimeSpan.FromSeconds(5));
                    Assert.True(save != null, "未找到「保存」按钮");
                    Assert.True(TryInvokeOrClick(save!), "无法触发保存");

                    // 5) 等待对话框从顶层窗口集合消失（IsAvailable 对已关闭窗口可能返回过期值）
                    var closed = UiHelpers.Poll<object>(() =>
                    {
                        try
                        {
                            var stillOpen = _fx.App.GetAllTopLevelWindows(_fx.Automation)
                                .Any(w =>
                                {
                                    try { return w.Title?.Contains("流程节点编辑") == true; }
                                    catch { return false; }
                                });
                            return stillOpen ? null : new object();
                        }
                        catch { return new object(); }
                    }, TimeSpan.FromSeconds(15));
                    Assert.True(closed != null, "保存后「流程节点编辑」窗口未关闭（可能被校验拦截）");

                    // 6) 校验落库
                    var saved = UiHelpers.Poll<FlowNode>(() =>
                    {
                        using var db = new SageLightDbContext();
                        return db.FlowNodes.AsNoTracking()
                            .FirstOrDefault(n => n.FlowId == flowId && n.NodeName == nodeName);
                    }, TimeSpan.FromSeconds(15));
                    Assert.True(saved != null, $"节点未保存到数据库：{nodeName}");
                    Assert.Equal(flowId, saved!.FlowId);
                    Assert.False(saved.IsStartNode);
                    Assert.Equal((short)215, saved.CirculationMethod);
                    Assert.Equal((short)211, saved.CirculationRule);

                    // 7) 节点页应自动刷新出现新节点
                    var row = UiHelpers.Poll(() =>
                        nodeWin!.FindFirstDescendant(cf => cf.ByName(nodeName)),
                        TimeSpan.FromSeconds(10));
                    Assert.True(row != null, "节点配置页未刷新出新节点");
                    UiHelpers.Capture(nodeWin!, "TC-WFUI-03_saved");
                    _out.WriteLine($"UIA 填写并保存节点成功：NodeID={saved.NodeId}, Name={nodeName} ✓");
                }
                finally
                {
                    try { nodeWin!.Close(); } catch { }
                }
            }
            finally
            {
                try { pageWin!.Close(); } catch { }
                UiHelpers.Sleep(300);
            }
        }
        finally
        {
            try
            {
                using var db = new SageLightDbContext();
                if (flowId > 0)
                {
                    foreach (var n in db.FlowNodes.Where(x => x.FlowId == flowId).ToList())
                        db.FlowNodes.Remove(n);
                    var f = db.FlowBaseInfos.Find(flowId);
                    if (f != null) db.FlowBaseInfos.Remove(f);
                    db.SaveChanges();
                }
            }
            catch (Exception ex)
            {
                _out.WriteLine($"清理临时流程失败：{ex.Message}");
            }
        }
    }

    /// <summary>优先 InvokePattern；不支持时回退鼠标点击。</summary>
    private static bool TryInvokeOrClick(AutomationElement element)
    {
        try
        {
            element.AsButton().Invoke();
            return true;
        }
        catch { }
        try
        {
            element.Click();
            return true;
        }
        catch { return false; }
    }
}
