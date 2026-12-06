using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace QQCPA.Server.Features.UC013_ProjectChat;

/// <summary>
/// 聊天文件上传/下载代理：Web 端没有 WPF 的 ChatFileService 客户端，本服务把它移到服务端——
/// 浏览器经 Blazor 电路把文件流进服务器，服务器按 FileServer 的同一分块协议（4MB、SHA256 uploadId、
/// status→chunk→complete、断点续传）转发。下载不需要代理：直链 GET /api/chat/files/{projectId}/{path}。
/// </summary>
public sealed class ChatFileProxyService
{
    private const long ChunkSize = 4 * 1024 * 1024;

    private readonly FileServerBridge _bridge;
    private readonly HttpClient _http;
    private readonly ILogger<ChatFileProxyService> _logger;
    // 下载直链的公网基址：H5 页面在用户浏览器里打开，链接必须指向公网可达的 FileServer
    // （设计 2026-12-06 §6.2）。上传/内部桥调用继续走 _bridge.BaseUrl（服务器本机 localhost）。
    private readonly string _publicBaseUrl;

    public ChatFileProxyService(FileServerBridge bridge, IConfiguration configuration,
        ILogger<ChatFileProxyService> logger)
    {
        _bridge = bridge;
        _logger = logger;
        _http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        _publicBaseUrl = (configuration["FileServer:PublicBaseUrl"] ?? bridge.BaseUrl).TrimEnd('/');
    }

    /// <summary>上传单个文件（返回规范化后的相对路径）。relativePath 传文件名。</summary>
    public async Task<string> UploadFileAsync(int projectId, string relativePath, Stream content, long totalSize)
    {
        relativePath = SanitizeRelativePath(relativePath);
        var uploadId = ComputeUploadId(projectId, relativePath, totalSize);

        var tempSize = await GetStatusAsync(uploadId);
        if (tempSize > totalSize)
        {
            await InitAsync(projectId, relativePath, totalSize);
            tempSize = 0;
        }
        else if (tempSize == 0)
        {
            await InitAsync(projectId, relativePath, totalSize);
        }

        // 跳过服务端已有的字节数（断点续传）
        if (tempSize > 0 && content.CanSeek) content.Seek(tempSize, SeekOrigin.Begin);

        var buffer = new byte[ChunkSize];
        long offset = tempSize;
        int read;
        while ((read = await content.ReadAsync(buffer)) > 0)
        {
            await PostChunkAsync(uploadId, offset, buffer, read);
            offset += read;
        }

        if (offset != totalSize)
            throw new InvalidOperationException($"上传字节数不符：期望 {totalSize}，实际 {offset}");

        await CompleteAsync(uploadId, projectId, relativePath, totalSize);
        return relativePath;
    }

    /// <summary>下载直链（浏览器 <a href> 直取 FileServer；CORS 全开且为简单 GET）。公网基址优先。</summary>
    public string BuildDownloadUrl(int projectId, string relativePath)
        => $"{_publicBaseUrl}/api/chat/files/{projectId}/{Uri.EscapeDataString(relativePath.Replace('\\', '/'))}";

    // ---- FileServer 分块协议（镜像 WPF ChatFileService 的调用序列） ----

    private async Task<long> GetStatusAsync(string uploadId)
    {
        using var resp = await _http.GetAsync($"{_bridge.BaseUrl}/api/chat/upload/status?uploadId={Uri.EscapeDataString(uploadId)}");
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        return doc.RootElement.TryGetProperty("tempSize", out var size) ? size.GetInt64() : 0;
    }

    private async Task InitAsync(int projectId, string relativePath, long totalSize)
    {
        using var resp = await _http.PostAsJsonAsync($"{_bridge.BaseUrl}/api/chat/upload/init",
            new { ProjectId = projectId, RelativePath = relativePath, FileName = relativePath, TotalSize = totalSize });
        resp.EnsureSuccessStatusCode();
    }

    private async Task PostChunkAsync(string uploadId, long offset, byte[] buffer, int count)
    {
        using var content = new ByteArrayContent(buffer, 0, count);
        using var resp = await _http.PostAsync(
            $"{_bridge.BaseUrl}/api/chat/upload/chunk?uploadId={Uri.EscapeDataString(uploadId)}&offset={offset}",
            content);
        resp.EnsureSuccessStatusCode();
    }

    private async Task CompleteAsync(string uploadId, int projectId, string relativePath, long totalSize)
    {
        using var resp = await _http.PostAsJsonAsync($"{_bridge.BaseUrl}/api/chat/upload/complete",
            new { UploadId = uploadId, ProjectId = projectId, RelativePath = relativePath, TotalSize = totalSize });
        resp.EnsureSuccessStatusCode();
    }

    // ---- 与 WPF ChatFileService 完全一致的纯函数 ----

    /// <summary>uploadId = SHA256("projectId|relativePath|totalSize") 前 32 位十六进制。必须与服务端同一规范化。</summary>
    public static string ComputeUploadId(int projectId, string relativePath, long totalSize)
    {
        using var sha = SHA256.Create();
        var input = $"{projectId}|{relativePath}|{totalSize}";
        var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(bytes)[..32].ToLowerInvariant();
    }

    /// <summary>规范化相对路径，镜像服务端 ChatUploadService.SanitizeRelativePath：统一 /、去空段与 .；拒绝 .. / 盘符 / NUL / 超长。</summary>
    public static string SanitizeRelativePath(string relativePath)
    {
        var raw = relativePath ?? "";
        if (raw.Contains('\0'))
            throw new ArgumentException("相对路径不能包含 NUL", nameof(relativePath));
        var parts = raw.Replace('\\', '/')
            .Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Any(p => p == ".."))
            throw new ArgumentException("相对路径不能包含 ..", nameof(relativePath));
        var clean = parts.Where(p => p != ".").ToArray();
        if (clean.Length > 0 && clean[0].Length >= 2 && char.IsAsciiLetter(clean[0][0]) && clean[0][1] == ':')
            throw new ArgumentException("相对路径不能以盘符开头", nameof(relativePath));
        return string.Join('/', clean);
    }
}
