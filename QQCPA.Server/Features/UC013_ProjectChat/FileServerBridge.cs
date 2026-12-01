using Microsoft.AspNetCore.SignalR.Client;
using System.Net.Http.Json;
using System.Text.Json;

namespace QQCPA.Server.Features.UC013_ProjectChat;

/// <summary>
/// QQCPA.Server → QQCPA.FileServer(5000) 的桥：
/// ① 持一条到 /chatHub 的 SignalR 长连接，把 WPF 客户端广播的 MessageAdded 事件转进 ChatEventBus；
/// ② Web 端发消息后，经同一条连接调用 NotifyNewMessage 回广播给所有 WPF 客户端——
///    这样 Web 与桌面共用同一套「写库端自己广播」协议，互通不需要改 FileServer。
/// 连接断开由无限重连策略兜底；通知失败静默丢弃（fire-and-forget，与 WPF ChatService 同语义）。
/// </summary>
public sealed class FileServerBridge : IHostedService, IDisposable
{
    private readonly ChatEventBus _bus;
    private readonly ILogger<FileServerBridge> _logger;
    private readonly string _baseUrl;
    private HubConnection? _hub;
    private readonly HttpClient _http = new();

    public FileServerBridge(IConfiguration configuration, ChatEventBus bus, ILogger<FileServerBridge> logger)
    {
        _bus = bus;
        _logger = logger;
        _baseUrl = (configuration["FileServer:BaseUrl"] ?? "http://localhost:5000").TrimEnd('/');
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        _hub = new HubConnectionBuilder()
            .WithUrl(_baseUrl + "/chatHub")
            .WithAutomaticReconnect(new[]
            {
                TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4),
                TimeSpan.FromSeconds(8), TimeSpan.FromSeconds(16), TimeSpan.FromSeconds(30)
            })
            .Build();

        _hub.On<int, int>("MessageAdded", (projectId, messageId) =>
        {
            try { _bus.Publish(projectId, messageId); }
            catch (Exception ex) { _logger.LogWarning(ex, "扇出群聊事件失败 projectId={ProjectId}", projectId); }
        });

        _ = ConnectWithRetryAsync(cancellationToken);
        await Task.CompletedTask;
    }

    private async Task ConnectWithRetryAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested && _hub is not null)
        {
            try
            {
                await _hub.StartAsync(cancellationToken);
                _logger.LogInformation("已连接 FileServer 群聊 Hub（{BaseUrl}/chatHub）", _baseUrl);
                return;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "FileServer 群聊 Hub 连接失败，10 秒后重试（FileServer 未启动？）");
                await Task.Delay(TimeSpan.FromSeconds(10), cancellationToken);
            }
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_hub is not null)
        {
            try { await _hub.DisposeAsync(); }
            catch { /* 关停阶段的异常直接吞掉 */ }
        }
    }

    /// <summary>Web 端写库后调用：经 FileServer hub 回广播给 WPF 客户端。连接未就绪时返回 false（调用方自行降级）。</summary>
    public async Task<bool> TryNotifyNewMessageAsync(int projectId, int messageId)
    {
        if (_hub is not { State: HubConnectionState.Connected }) return false;
        try
        {
            await _hub.InvokeAsync("NotifyNewMessage", projectId, messageId);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "NotifyNewMessage 失败 projectId={ProjectId}", projectId);
            return false;
        }
    }

    /// <summary>
    /// 钉钉机器人提醒（经 FileServer 的 /api/dingtalk/robot/send 代理，与 WPF DingTalkClientService 同端点）。
    /// body { userIds: [...], content, title }，失败返回 200+ok=false 也不触发重试。
    /// </summary>
    public async Task SendRobotMessageAsync(
        IReadOnlyList<string> dingTalkUserIds, string content, string? title = null)
    {
        if (dingTalkUserIds.Count == 0) return;
        try
        {
            await _http.PostAsJsonAsync(_baseUrl + "/api/dingtalk/robot/send",
                new { userIds = dingTalkUserIds, content, title },
                new JsonSerializerOptions(JsonSerializerDefaults.Web));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "钉钉机器人提醒发送失败");
        }
    }

    /// <summary>FileServer 基地址（聊天文件下载直链用）。</summary>
    public string BaseUrl => _baseUrl;

    public void Dispose() => _http.Dispose();
}
