using QQCPA.Services;
using System;
using System.Threading.Tasks;
using Xunit;

namespace QQCPA.UITests;

/// <summary>spec 2026-09-19B §7.2 / TC-CHAT-*：`_currentProjectId` 的语义是
/// 「本面板**意图**所在的组」，不是「已成功加入的组」。
///
/// 断线期间的 Join 早退若不记录意图，Reconnected 处理器（ChatService.cs:52-59）会按过期的
/// `_currentProjectId` 重新入组——面板显示项目 B、连接却加入项目 A，静默接错群。
///
/// 观察手段：把服务指向死端口（127.0.0.1:1）→ 确定性地断线，无需 FileServer。
/// 死端口连接被拒是即时的，不会等待超时。
///
/// **本类不是纯函数测试**：`ChatService` 的字段初始化器里有 `new SageLightDbContext()`，
/// 构造即需要连接串，故**必须**进后端集合、**必须**调 TestConfigBootstrap.Ensure()
/// （不满足全局约束里「纯函数测试类不加该 attribute」的豁免条件）。</summary>
[Collection("QQCPA Backend")]
public class ChatServiceIntentTests
{
    private const string DeadServer = "http://127.0.0.1:1";
    private const int ProjectA = 52901;
    private const int ProjectB = 52902;

    public ChatServiceIntentTests() => TestConfigBootstrap.Ensure();

    [Fact(DisplayName = "TC-CHAT-01 断线时 Join(B) 也要记下意图 B")]
    public async Task JoinWhileDisconnected_RecordsIntent()
    {
        var chat = new ChatService(DeadServer);
        Assert.False(chat.IsConnected);   // 前置：死端口上连不上

        await chat.JoinProjectAsync(ProjectB);

        // 前置的后半段才有意义：证明这次 Join 是在**断线态**下跑的
        // （新建的连接对象本来就是 Disconnected，Join 之前断言说明不了死端口）。
        Assert.False(chat.IsConnected);
        Assert.Equal(ProjectB, chat.CurrentProjectIdForTest);
    }

    [Fact(DisplayName = "TC-CHAT-02 断线时 Leave(B) 要把意图清 0（否则重连会复活已关闭的群）")]
    public async Task LeaveWhileDisconnected_ClearsIntent()
    {
        var chat = new ChatService(DeadServer);
        await chat.JoinProjectAsync(ProjectB);

        await chat.LeaveProjectAsync(ProjectB);

        Assert.Equal(0, chat.CurrentProjectIdForTest);
    }

    [Fact(DisplayName = "TC-CHAT-03 断线时从 A 切到 B，意图是 B 而不是 A（重连加入的将是 B）")]
    public async Task SwitchWhileDisconnected_IntentIsNewProject()
    {
        var chat = new ChatService(DeadServer);
        await chat.JoinProjectAsync(ProjectA);

        await chat.JoinProjectAsync(ProjectB);

        Assert.Equal(ProjectB, chat.CurrentProjectIdForTest);
    }

    [Fact(DisplayName = "TC-CHAT-04 断线时 Leave 一个「不是当前意图」的项目，不得清掉意图")]
    public async Task LeaveOtherProject_KeepsIntent()
    {
        // `if (_currentProjectId == projectId) _currentProjectId = 0;` 这一行**本身就是**本次的修复
        //（39f0012 引入），不是「修前的守卫」——修前 `LeaveProjectAsync` 根本没有清意图的动作。
        // 若它被简化成无条件 `_currentProjectId = 0`，本用例会红：
        // 因为 Leave(A) 时当前意图是 B，正确实现必须保留 B
        //（否则重连不回 B，正是本次要修的缺陷）。
        var chat = new ChatService(DeadServer);
        await chat.JoinProjectAsync(ProjectA);
        await chat.JoinProjectAsync(ProjectB);

        await chat.LeaveProjectAsync(ProjectA);   // 退的不是当前所在的项目

        Assert.Equal(ProjectB, chat.CurrentProjectIdForTest);
    }
}
