using QQCPA.Services;
using System;
using System.Threading.Tasks;
using Xunit;

namespace QQCPA.UITests;

/// <summary>spec 2026-09-19B §7.2 / TC-CHAT-*：`_currentProjectId` 的语义是
/// 「本面板**意图**所在的组」，不是「已成功加入的组」。
///
/// 断线期间的 Join 早退若不记录意图，Reconnected 处理器（ChatService.cs:43-50）会按过期的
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
}
