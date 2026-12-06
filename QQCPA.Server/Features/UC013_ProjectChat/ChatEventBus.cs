namespace QQCPA.Server.Features.UC013_ProjectChat;

/// <summary>
/// 群聊新消息进程内事件总线：FileServerBridge（监听 5000 /chatHub 的 MessageAdded 广播，
/// 即 WPF 客户端发的消息）经它把事件扇出给所有打开中的 Blazor 电路（聊天页签订阅后增量拉取）。
/// </summary>
public sealed class ChatEventBus
{
    /// <summary>收到新消息（projectId, messageId）。在 hub 回调线程上触发，订阅方自行调度。</summary>
    public event Action<int, int>? MessageAdded;

    public void Publish(int projectId, int messageId)
        => MessageAdded?.Invoke(projectId, messageId);
}
