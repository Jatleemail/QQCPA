using Microsoft.AspNetCore.SignalR;

namespace QQCPA.FileServer;

/// <summary>项目群聊推送中心：入组/退组/新消息通知（只做中继，不写库）。</summary>
public class ProjectChatHub : Hub
{
    public async Task JoinProject(int projectId) =>
        await Groups.AddToGroupAsync(Context.ConnectionId, "project-" + projectId);

    public async Task LeaveProject(int projectId) =>
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, "project-" + projectId);

    public async Task NotifyNewMessage(int projectId, int messageId) =>
        await Clients.Group("project-" + projectId).SendAsync("MessageAdded", projectId, messageId);
}
