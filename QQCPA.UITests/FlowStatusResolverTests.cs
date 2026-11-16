using System;
using System.Collections.Generic;
using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// 项目列表「状态」列的流程状态分类器直测（设计 2026-11-16 §1：流程优先、状态兜底）：
///   - 有 open 当前行且非终端 → 节点名
///   - 有 open 当前行、终端节点、Status 属完成/终止类（94/95/96）→「已结束」
///   - 有 open 当前行、终端节点但 Status 仍在进行中（92/93）→ 节点名（不得误吞）
///   - 无 open 当前行但有过流转历史 →「已结束」
///   - 无任何流转行 → 回退真实 Status 字典文本（由调用方 LookupStatus 提供）
///
/// 分类器只负责「用哪一路文本」，状态字典映射仍在调用方；删除管控/勾选门禁继续用真实 Status。
/// </summary>
[Collection("QQCPA Backend")]
public sealed class FlowStatusResolverTests
{
    private static readonly Dictionary<short, string> StatusTexts = new()
    {
        [0] = "未开始",
        [90] = "未开始",
        [92] = "进行中",
        [93] = "审核中",
        [94] = "已结束",
        [95] = "已终止",
        [96] = "已完结",
    };

    private static string LookupStatus(short status) =>
        StatusTexts.TryGetValue(status, out var text) ? text : status.ToString();

    [Fact(DisplayName = "TC-FLOWSTATUS-01 open 非终端 → 节点名")]
    public void TC_FLOWSTATUS_01_OpenNonTerminalShowsNodeName()
    {
        var text = FlowStatusResolver.Resolve(
            projectStatus: (short)92,
            openNodeName: "财务审核",
            openNodeIsTerminal: false,
            hasFlowHistory: true,
            statusTextLookup: LookupStatus);

        Assert.Equal("财务审核", text);
    }

    [Fact(DisplayName = "TC-FLOWSTATUS-02 open 终端 + Status94 → 已结束")]
    public void TC_FLOWSTATUS_02_OpenTerminalWithFinishedStatusShowsEnded()
    {
        var text = FlowStatusResolver.Resolve(
            projectStatus: (short)94,
            openNodeName: "报告完成",
            openNodeIsTerminal: true,
            hasFlowHistory: true,
            statusTextLookup: LookupStatus);

        Assert.Equal("已结束", text);
    }

    [Fact(DisplayName = "TC-FLOWSTATUS-03 open 终端 + Status92 → 节点名（不误吞进行中）")]
    public void TC_FLOWSTATUS_03_OpenTerminalButStillInProgressShowsNodeName()
    {
        // 终端节点仍挂着 open 当前行、但项目 Status 仍是进行中：流程实际尚未办结
        var text = FlowStatusResolver.Resolve(
            projectStatus: (short)92,
            openNodeName: "报告完成",
            openNodeIsTerminal: true,
            hasFlowHistory: true,
            statusTextLookup: LookupStatus);

        Assert.Equal("报告完成", text);
    }

    [Fact(DisplayName = "TC-FLOWSTATUS-04 无 open 但有流转历史 → 已结束")]
    public void TC_FLOWSTATUS_04_NoOpenWithHistoryShowsEnded()
    {
        var text = FlowStatusResolver.Resolve(
            projectStatus: (short)92,
            openNodeName: null,
            openNodeIsTerminal: false,
            hasFlowHistory: true,
            statusTextLookup: LookupStatus);

        Assert.Equal("已结束", text);
    }

    [Fact(DisplayName = "TC-FLOWSTATUS-05 无任何流转 + Status95 → 状态字典文本")]
    public void TC_FLOWSTATUS_05_NoFlowFallsBackToStatusText()
    {
        var lookupCalls = new List<short>();
        string SpyLookup(short status)
        {
            lookupCalls.Add(status);
            return LookupStatus(status);
        }

        var text = FlowStatusResolver.Resolve(
            projectStatus: (short)95,
            openNodeName: null,
            openNodeIsTerminal: false,
            hasFlowHistory: false,
            statusTextLookup: SpyLookup);

        // 走的是调用方的字典（本测试里 95 = 已终止），而不是分类器硬编码的「已结束」
        Assert.Equal("已终止", text);
        Assert.Equal(new[] { (short)95 }, lookupCalls);
    }

    [Fact(DisplayName = "TC-FLOWSTATUS-06 无流转 + Status0 → 未开始")]
    public void TC_FLOWSTATUS_06_NoFlowStatusZeroShowsNotStarted()
    {
        var text = FlowStatusResolver.Resolve(
            projectStatus: (short)0,
            openNodeName: null,
            openNodeIsTerminal: false,
            hasFlowHistory: false,
            statusTextLookup: LookupStatus);

        Assert.Equal("未开始", text);
    }
}
