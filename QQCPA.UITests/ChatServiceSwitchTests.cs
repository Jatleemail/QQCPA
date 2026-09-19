using QQCPA.Services;
using System.Threading.Tasks;
using Xunit;

namespace QQCPA.UITests;

/// <summary>spec 2026-09-19B §7.2 的切换路径：**已连接**时 A→B 必须真的先离开 A。
/// 与 ChatServiceIntentTests 分文件是刻意的：那三个用例不需要 FileServer，本文件需要。
/// 前置：FileServer 在线（本仓既有约定，见 ProjectFilesEndpointTests.RequireServer）。</summary>
[Collection("QQCPA Backend")]
public class ChatServiceSwitchTests
{
    private const int ProjectA = 52901;
    private const int ProjectB = 52902;

    public ChatServiceSwitchTests() => TestConfigBootstrap.Ensure();

    /// <summary>录制「被请求退群」，然后交给基类真的去退。</summary>
    private sealed class RecordingChatService : ChatService
    {
        public System.Collections.Generic.List<int> LeaveRequests { get; } = new();
        public override async Task LeaveProjectAsync(int projectId)
        {
            LeaveRequests.Add(projectId);
            await base.LeaveProjectAsync(projectId);
        }
    }

    [Fact(DisplayName = "TC-CHAT-05 已连接时 A→B：先离开 A（previous 快照不可省）")]
    public async Task SwitchWhileConnected_LeavesPreviousGroup()
    {
        RequireServer();
        var chat = new RecordingChatService();
        await chat.JoinProjectAsync(ProjectA);
        Assert.True(chat.IsConnected);          // 前置：真连上了，否则本用例证明不了任何事
        chat.LeaveRequests.Clear();

        await chat.JoinProjectAsync(ProjectB);

        // 若把 previous 内联（守卫退化成 _currentProjectId != projectId，恒假），
        // 这里会是空列表 —— A 从未被离开，客户端同时留在两个组里。
        Assert.Equal(new[] { ProjectA }, chat.LeaveRequests);
        Assert.Equal(ProjectB, chat.CurrentProjectIdForTest);
    }

    private static void RequireServer()
    {
        using var http = new System.Net.Http.HttpClient { BaseAddress = new System.Uri("http://localhost:5000") };
        var resp = http.GetAsync("/healthz").GetAwaiter().GetResult();
        Assert.True(resp.IsSuccessStatusCode,
            "FileServer 未在线：先启动 QQCPA.FileServer（http://localhost:5000/healthz）");
    }
}
