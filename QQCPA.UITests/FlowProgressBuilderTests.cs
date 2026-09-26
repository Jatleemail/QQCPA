using QQCPA.Models;
using QQCPA.Views.ProjectManagement;
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// 流程进度控件：一节点一格（含未开始节点）、三态配色、顺序规则。
/// 纯规则，无 UI、无 DB。
/// </summary>
public class FlowProgressBuilderTests
{
    // ---------- 夹具：流程 1「项目流程」的真实模板结构（含分支与回边） ----------

    private static FlowNode N(int id, string name, string next = "", bool start = false) => new()
    {
        NodeId = id,
        NodeName = name,
        NextNode = next,
        IsStartNode = start,
        FlowId = 1,
    };

    private static FlowDealTransation T(
        int transId, int nodeId, string? create, string? complete = null,
        bool current = false, string? todoUser = null) => new()
    {
        TransationId = transId,
        NodeId = nodeId,
        CreateTime = create == null ? null : DateTime.Parse(create),
        CompleteTime = complete == null ? null : DateTime.Parse(complete),
        IsCurrentDeal = current,
        ToDoUser = todoUser,
        TransationGuid = "G",
    };

    private static List<FlowNode> Flow1Template() => new()
    {
        N(1262, "项目开始", "58", start: true),
        N(58,   "项目分配", "80,2302"),   // 分支：走向项目提交，或绕二次分配
        N(2302, "二次分配", "80"),
        N(80,   "项目提交", "92,139"),    // 分支：项目审核，或直接项目终止
        N(92,   "项目审核", "139,1264"),
        N(1264, "客户确认", "104"),
        N(104,  "项目终审", "116,139"),
        N(116,  "出具报告", "122,1271"), // 分支：报告完成，或先上传工商
        N(1271, "上传工商", "122"),
        N(122,  "报告完成", "127"),
        N(127,  "项目结束", ""),
        N(139,  "项目终止", "0"),        // 终止哨兵，非真实节点
    };

    /// <summary>真实项目 20493087 的历史（停在「报告完成」进行中）：
    /// 项目提交/项目审核来回走了 8 遍，此处保留少量重复行。</summary>
    private static List<FlowDealTransation> RealHistory() => new()
    {
        T(55915, 1262, "2015-08-13 12:58", "2015-08-13 12:58:26"),
        T(55916, 58,   "2015-08-13 12:58", "2015-08-26 11:43:25"), // 与上一行同分，靠 TransationId 定序
        T(56120, 80,   "2015-08-26 11:43", "2015-08-26 17:46:51"),
        T(56179, 92,   "2015-08-26 17:47", "2015-08-27 13:00:11"),
        T(56204, 80,   "2015-08-27 13:02", "2015-08-27 13:02:43"), // 重复节点
        T(56205, 92,   "2015-08-27 14:45", "2015-08-27 14:45:23"), // 重复节点
        T(56237, 1264, "2015-08-31 12:29", "2015-09-01 16:27:20"),
        T(56396, 104,  "2015-09-08 09:20", "2015-09-08 13:50:16"),
        T(56402, 116,  "2015-09-08 13:50", "2015-09-09 10:53:35"),
        T(56413, 122,  "2015-09-09 10:54", null, current: true, todoUser: "558"),
    };

    /// <summary>同一项目的另一时刻：全部办结、没有进行中节点。
    /// 用来单独考察锚点插入顺序（有进行中节点时会隐藏未开始节点，把那批格子挡住看不见）。</summary>
    private static List<FlowDealTransation> RealHistoryAllCompleted()
    {
        var history = RealHistory();
        var current = history.First(t => t.NodeId == 122);
        current.IsCurrentDeal = false;
        current.CompleteTime = DateTime.Parse("2015-09-09 11:30:00");
        current.ToDoUser = null;
        return history;
    }

    // ---------- TC-01：模板全量 + 实际主线为骨，未走节点插到前驱之后 ----------

    [Fact(DisplayName = "TC-FLOW-01 未开始节点按前驱锚点插入，顺序与设计一致")]
    public void Build_InsertsPendingNodesAfterTheirWalkedPredecessor()
    {
        // 用「全部办结」的历史：没有进行中节点，所以未开始节点不会被隐藏，
        // 四个锚点插入位（二次分配/项目终止/上传工商/项目结束）都看得见。
        var items = FlowProgressBuilder.Build(RealHistoryAllCompleted(), Flow1Template());

        // 用连接字符串比较，失败时能看到完整顺序（数组比较会被 xunit 截断）
        Assert.Equal(
            "项目开始|项目分配|二次分配|项目提交|项目审核|客户确认"
            + "|项目终审|项目终止|出具报告|上传工商|报告完成|项目结束",
            Names(items));
    }

    // ---------- TC-07：隐藏排在进行中节点之前的未开始节点 ----------

    [Fact(DisplayName = "TC-FLOW-07 隐藏排在进行中节点之前的未开始节点（已被绕过的岔路）")]
    public void Build_HidesPendingNodesBeforeCurrentNode()
    {
        // RealHistory 停在「报告完成」进行中：它前面的 二次分配/项目终止/上传工商
        // 都是当时选了别的分支、再也走不到的岔路，应当隐藏；进行中之后的项目结束保留。
        var items = FlowProgressBuilder.Build(RealHistory(), Flow1Template());

        Assert.Equal(
            "项目开始|项目分配|项目提交|项目审核|客户确认"
            + "|项目终审|出具报告|报告完成|项目结束",
            Names(items));

        // 进行中节点之后的那格仍然是未开始，且首格标记跟着左移后重算
        Assert.True(items[8].IsPending);
        Assert.True(items[0].IsFirst);
        Assert.True(items[7].IsCurrent);
    }

    // ---------- TC-02：三态判定与格内文本 ----------

    [Fact(DisplayName = "TC-FLOW-02 已完成/进行中/未开始三态，已完成取最后一次完成时间")]
    public void Build_MarksThreeStatesAndShowsLastCompleteTime()
    {
        var items = FlowProgressBuilder.Build(RealHistory(), Flow1Template());
        var byName = items.ToDictionary(i => i.NodeName);

        // 已走过且已办结：绿色，带完成时间（项目提交走了两遍，取最后一次）
        var submit = byName["项目提交"];
        Assert.True(submit.IsCompleted);
        Assert.False(submit.IsCurrent);
        Assert.False(submit.IsPending);
        Assert.Equal("已完成", submit.StatusText);
        Assert.Equal("2015-08-27 13:02", submit.CompleteTimeText);

        // 当前节点：蓝色，无完成时间
        var current = byName["报告完成"];
        Assert.True(current.IsCurrent);
        Assert.False(current.IsCompleted);
        Assert.Equal("进行中", current.StatusText);
        Assert.Equal("", current.CompleteTimeText);

        // 未开始节点：灰色
        var pending = byName["项目结束"];
        Assert.True(pending.IsPending);
        Assert.False(pending.IsCompleted);
        Assert.False(pending.IsCurrent);
        Assert.Equal("未开始", pending.StatusText);
        Assert.Equal("", pending.CompleteTimeText);
    }

    // ---------- TC-03：没有已走过前驱的节点追加到末尾 ----------

    [Fact(DisplayName = "TC-FLOW-03 找不到已走过前驱的未开始节点追加到末尾，不按 NodeID 插队")]
    public void Build_UnanchoredPendingNodeGoesToEnd()
    {
        var template = new List<FlowNode>
        {
            N(10, "A", "20,30", start: true),
            N(20, "B", ""),
            N(30, "有锚", ""),
            N(25, "孤立", ""),   // 无任何前驱，NodeID 却比「有锚」小
        };
        var history = new List<FlowDealTransation>
        {
            T(1, 10, "2020-01-01 09:00", "2020-01-01 09:00:00"),
            T(2, 20, "2020-01-02 09:00", "2020-01-02 09:00:00"),
        };

        var items = FlowProgressBuilder.Build(history, template);

        Assert.Equal("A|有锚|B|孤立", Names(items));
    }

    // ---------- TC-04：isCurrentDeal 与 CompleteTime 冲突时的优先级 ----------

    [Fact(DisplayName = "TC-FLOW-04 标了 isCurrentDeal 但已有完成时间的节点算已完成，不算进行中")]
    public void Build_CurrentFlagWithCompleteTimeCountsAsCompleted()
    {
        var template = new List<FlowNode> { N(1, "A", "2", start: true), N(2, "B", "") };
        var history = new List<FlowDealTransation>
        {
            T(1, 1, "2020-01-01 09:00", "2020-01-01 10:00:00", current: true),
        };

        var item = FlowProgressBuilder.Build(history, template)[0];

        Assert.True(item.IsCompleted);
        Assert.False(item.IsCurrent);
        Assert.Equal("已完成", item.StatusText);
    }

    // ---------- TC-05：模板有环时不死循环 ----------

    [Fact(DisplayName = "TC-FLOW-05 模板含回边环时锚点查找能终止")]
    public void Build_TerminatesOnCyclicTemplate()
    {
        var template = new List<FlowNode>
        {
            N(1, "A", "2", start: true),
            N(2, "B", "3"),
            N(3, "C", "2"),   // 回边：C -> B
        };
        var history = new List<FlowDealTransation> { T(1, 1, "2020-01-01 09:00", "2020-01-01 09:00:00") };

        var items = FlowProgressBuilder.Build(history, template);

        Assert.Equal("A|B|C", Names(items));
    }

    // ---------- TC-06：CreateTime 同分时用 TransationID 定序 ----------

    [Fact(DisplayName = "TC-FLOW-06 CreateTime 同分（smalldatetime 只到分钟）时按 TransationID 定序")]
    public void Build_BreaksCreateTimeTiesByTransationId()
    {
        // 两条记录同一分钟，NodeID 顺序(58 < 1262)与真实先后相反，只能靠 TransationID 分
        var template = new List<FlowNode> { N(1262, "项目开始", "58", start: true), N(58, "项目分配", "") };
        var history = new List<FlowDealTransation>
        {
            T(599, 1262, "2015-08-13 12:58", "2015-08-13 12:58:26"),
            T(600, 58,   "2015-08-13 12:58", "2015-08-26 11:43:25"),
        };

        var items = FlowProgressBuilder.Build(history, template);

        Assert.Equal("项目开始|项目分配", Names(items));
    }

    private static string Names(IEnumerable<FlowNodeItem> items) =>
        string.Join("|", items.Select(i => i.NodeName));
}
