using System;
using System.Collections.Generic;
using System.Configuration;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace QQCPA.Services;

/// <summary>
/// 聊天文件分块上传/下载 HTTP 客户端（断点续传）。只负责字节传输，
/// 落库与消息通知由调用方 ChatService/面板负责。
/// </summary>
public class ChatFileService
{
    public const int ChunkSize = 4194304; // 4MB，对齐 File_ChunkSize

    /// <summary>镜像服务端 ChatUploadService.MaxRelativePathLength（Windows 绝对路径长度上限）。</summary>
    private const int MaxRelativePathLength = 32767;

    private readonly HttpClient _http;
    /// <summary>路由组前缀：聊天 = /api/chat，项目文件管理 = /api/projectfiles（spec 2026-09-16 §6）。</summary>
    private readonly string _api;

    public ChatFileService(string? serverUrl = null, string? routePrefix = null) : this(serverUrl, null, routePrefix) { }

    /// <summary>可注入 HttpMessageHandler 的构造重载：让「服务端回 200 / 206 / 416」等分支可被直测。</summary>
    public ChatFileService(string? serverUrl, HttpMessageHandler? handler, string? routePrefix = null)
    {
        var url = serverUrl ?? ConfigurationManager.AppSettings["ChatServerUrl"] ?? "http://localhost:5000";
        _http = handler is null
            ? new HttpClient { BaseAddress = new Uri(url), Timeout = TimeSpan.FromMinutes(30) }
            : new HttpClient(handler) { BaseAddress = new Uri(url), Timeout = TimeSpan.FromMinutes(30) };
        _api = "/api/" + (string.IsNullOrEmpty(routePrefix) ? "chat" : routePrefix);
    }

    public static string ComputeUploadId(int projectId, string relativePath, long totalSize)
    {
        using var sha = System.Security.Cryptography.SHA256.Create();
        var input = $"{projectId}|{relativePath}|{totalSize}";
        var bytes = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(bytes)[..32].ToLowerInvariant();
    }

    /// <summary>规范化相对路径，镜像服务端 ChatUploadService.SanitizeRelativePath：
    /// 统一 /、去空段与 .；含 .. 段直接拒绝（防目录穿越）；首段以盘符开头（如 C:）同样拒绝，
    /// 否则 Path.Combine 会丢弃根前缀；NUL 与超长（&gt;32767）同样拒绝。抛 ArgumentException。
    /// 必须与服务器在 ComputeUploadId 之前使用同一规范化，否则 uploadId 分叉。</summary>
    private static string SanitizeRelativePath(string relativePath)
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
        var joined = string.Join('/', clean);
        if (joined.Length > MaxRelativePathLength)
            throw new ArgumentException("相对路径过长", nameof(relativePath));
        return joined;
    }

    /// <summary>上传单个文件，支持断点续传。返回 (相对路径, 字节数)。</summary>
    public async Task<(string Rel, long Size)> UploadFileAsync(int projectId, string relativePath, string localPath,
        IProgress<double>? progress = null, CancellationToken ct = default)
    {
        relativePath = SanitizeRelativePath(relativePath);
        var totalSize = new FileInfo(localPath).Length;
        var uploadId = ComputeUploadId(projectId, relativePath, totalSize);

        var tempSize = await GetStatusAsync(uploadId, ct);
        if (tempSize > totalSize)
        {
            await InitAsync(projectId, relativePath, totalSize, ct);
            tempSize = 0;
        }
        else if (tempSize == 0)
        {
            await InitAsync(projectId, relativePath, totalSize, ct);
        }

        long offset = tempSize;
        await using (var fs = File.OpenRead(localPath))
        {
            fs.Seek(offset, SeekOrigin.Begin);
            var buffer = new byte[ChunkSize];
            while (offset < totalSize)
            {
                ct.ThrowIfCancellationRequested();
                var toRead = (int)Math.Min(ChunkSize, totalSize - offset);
                var n = await fs.ReadAsync(buffer.AsMemory(0, toRead), ct);
                if (n <= 0) break;
                await PostChunkAsync(uploadId, offset, buffer, n, ct);
                offset += n;
                progress?.Report(offset / (double)totalSize);
            }
        }

        var rel = await CompleteAsync(uploadId, projectId, relativePath, totalSize, ct);
        return (rel, totalSize);
    }

    /// <summary>批量询问服务端哪些相对路径已存在——续传的唯一真相源（派生而非累加，天然幂等）。
    /// 服务端拒绝的非法路径不参与判定、原样回传，调用方记为单文件失败。</summary>
    public async Task<ChatUploadExistsResult> GetExistingAsync(int projectId, IReadOnlyList<string> relPaths,
        CancellationToken ct = default)
    {
        if (relPaths.Count == 0)
            return new ChatUploadExistsResult(new HashSet<string>(StringComparer.OrdinalIgnoreCase), Array.Empty<string>());

        var payload = JsonSerializer.Serialize(new { projectId, paths = relPaths });
        using var resp = await _http.PostAsync($"{_api}/upload/exists",
            new StringContent(payload, System.Text.Encoding.UTF8, "application/json"), ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));

        var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in doc.RootElement.GetProperty("existing").EnumerateArray())
            existing.Add(e.GetString()!);
        var invalid = doc.RootElement.GetProperty("invalid").EnumerateArray()
            .Select(e => e.GetString()!).ToList();
        return new ChatUploadExistsResult(existing, invalid);
    }

    /// <summary>拉取文件夹气泡要展示的文件清单（相对路径 + 字节数），按服务端返回顺序。
    /// 服务端上限 5 万条，超出时 Truncated=true，由面板提示「仅显示前 5 万个文件」。</summary>
    public async Task<ChatFolderFilesResult> ListFolderFilesAsync(int projectId, string prefix,
        CancellationToken ct = default)
    {
        var escaped = string.Join("/", (prefix ?? "").Replace('\\', '/')
            .Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Select(Uri.EscapeDataString));
        using var resp = await _http.GetAsync($"{_api}/upload/folder?projectId={projectId}&prefix={escaped}", ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));

        var list = new List<ChatFolderFileItem>();
        foreach (var f in doc.RootElement.GetProperty("files").EnumerateArray())
        {
            list.Add(new ChatFolderFileItem(f.GetProperty("path").GetString()!,
                f.GetProperty("size").GetInt64(), ParseMtime(f)));
        }

        var directories = new List<ChatFolderDirItem>();
        if (doc.RootElement.TryGetProperty("directories", out var dirs) && dirs.ValueKind == JsonValueKind.Array)
        {
            foreach (var d in dirs.EnumerateArray())
                directories.Add(new ChatFolderDirItem(d.GetProperty("path").GetString()!, ParseMtime(d)));
        }

        return new ChatFolderFilesResult(list, doc.RootElement.GetProperty("truncated").GetBoolean(), directories);
    }

    /// <summary>项目文件域新建目录。空目录是报告/修改文件夹通知的落点，创建后由清单的 directories 返回。</summary>
    public async Task<string> CreateProjectDirectoryAsync(int projectId, string relativePath,
        CancellationToken ct = default)
    {
        var payload = JsonSerializer.Serialize(new { projectId, relativePath });
        using var resp = await _http.PostAsync($"{_api}/mkdir",
            new StringContent(payload, System.Text.Encoding.UTF8, "application/json"), ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        return doc.RootElement.GetProperty("path").GetString()!;
    }

    private static DateTime? ParseMtime(JsonElement element)
    {
        if (element.TryGetProperty("mtime", out var m) && m.ValueKind == JsonValueKind.String
            && DateTime.TryParse(m.GetString(), System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal,
                out var dt))
            return dt;
        return null;
    }

    public async Task DownloadAsync(int projectId, string relativePath, string savePath, CancellationToken ct = default)
    {
        var escaped = string.Join("/", relativePath.Replace('\\', '/')
            .Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Select(Uri.EscapeDataString));
        var url = $"{_api}/files/{projectId}/{escaped}";
        using var resp = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        resp.EnsureSuccessStatusCode();
        var dir = Path.GetDirectoryName(savePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        await using var src = await resp.Content.ReadAsStreamAsync(ct);
        await using var dst = File.Create(savePath);
        await src.CopyToAsync(dst, ct);
    }

    /// <summary>下载单个文件到 savePath，支持断点续传：从 savePath 的现有长度发 Range 请求续写。</summary>
    public async Task<long> DownloadToFileAsync(int projectId, string relativePath, string savePath,
        IProgress<long>? progress = null, CancellationToken ct = default)
    {
        var escaped = string.Join("/", (relativePath ?? "").Replace('\\', '/')
            .Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Select(Uri.EscapeDataString));
        var url = $"{_api}/files/{projectId}/{escaped}";

        var dir = Path.GetDirectoryName(savePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        var existing = File.Exists(savePath) ? new FileInfo(savePath).Length : 0;

        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        if (existing > 0) req.Headers.Range = new RangeHeaderValue(existing, null);

        using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);

        // 416：本地已有的不短于服务端，无需再拉——直接视作已完成
        if (resp.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
            return existing;

        resp.EnsureSuccessStatusCode();

        // 只有服务端明确回了 206 才能追加。回 200 说明 Range 被忽略（服务端未开
        // enableRangeProcessing），此时必须截断重写，否则会把全量内容接在半截文件后面，
        // 写出一个长度翻倍、内容错乱的坏文件。
        var append = existing > 0 && resp.StatusCode == HttpStatusCode.PartialContent;
        var written = append ? existing : 0;

        await using var src = await resp.Content.ReadAsStreamAsync(ct);
        await using var dst = new FileStream(savePath,
            append ? FileMode.Append : FileMode.Create, FileAccess.Write);
        var buffer = new byte[81920];
        int n;
        while ((n = await src.ReadAsync(buffer, ct)) > 0)
        {
            await dst.WriteAsync(buffer.AsMemory(0, n), ct);
            written += n;
            progress?.Report(written);
        }
        return written;
    }

    /// <summary>删除服务端单文件或文件夹（递归）。404/400 由 EnsureSuccessStatusCode 抛 HttpRequestException。</summary>
    public async Task DeleteAsync(int projectId, string relativePath, CancellationToken ct = default)
    {
        var payload = JsonSerializer.Serialize(new { projectId, relativePath });
        using var resp = await _http.PostAsync($"{_api}/delete",
            new StringContent(payload, System.Text.Encoding.UTF8, "application/json"), ct);
        resp.EnsureSuccessStatusCode();
    }

    private async Task<long> GetStatusAsync(string uploadId, CancellationToken ct)
    {
        var resp = await _http.GetAsync($"{_api}/upload/status?uploadId={uploadId}", ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        return doc.RootElement.GetProperty("tempSize").GetInt64();
    }

    private async Task InitAsync(int projectId, string relativePath, long totalSize, CancellationToken ct)
    {
        var payload = JsonSerializer.Serialize(new { projectId, relativePath, fileName = Path.GetFileName(relativePath), totalSize });
        using var resp = await _http.PostAsync($"{_api}/upload/init",
            new StringContent(payload, System.Text.Encoding.UTF8, "application/json"), ct);
        resp.EnsureSuccessStatusCode();
    }

    private async Task PostChunkAsync(string uploadId, long offset, byte[] buffer, int count, CancellationToken ct)
    {
        var content = new ByteArrayContent(buffer, 0, count);
        using var resp = await _http.PostAsync($"{_api}/upload/chunk?uploadId={uploadId}&offset={offset}", content, ct);
        if (resp.StatusCode == System.Net.HttpStatusCode.Conflict)
            throw new IOException("分片偏移冲突，请重试（自动续传）");
        resp.EnsureSuccessStatusCode();
    }

    private async Task<string> CompleteAsync(string uploadId, int projectId, string relativePath, long totalSize, CancellationToken ct)
    {
        var payload = JsonSerializer.Serialize(new { uploadId, projectId, relativePath, totalSize });
        using var resp = await _http.PostAsync($"{_api}/upload/complete",
            new StringContent(payload, System.Text.Encoding.UTF8, "application/json"), ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        return doc.RootElement.GetProperty("path").GetString()!;
    }
}

/// <summary>批量存在性结果：Existing 为服务端确认已存在的规范化相对路径；Invalid 为服务端拒绝的非法路径。</summary>
public sealed record ChatUploadExistsResult(HashSet<string> Existing, IReadOnlyList<string> Invalid);

/// <summary>文件夹清单一行。Mtime 为文件管理面板新增（spec §6），聊天用法不消费。</summary>
public sealed record ChatFolderFileItem(string Path, long Size, DateTime? Mtime = null);

/// <summary>清单中的目录项。空目录靠它出现在文件面板（报告/修改文件夹通知的落点）。</summary>
public sealed record ChatFolderDirItem(string Path, DateTime? Mtime = null);

/// <summary>文件夹清单结果。Truncated 表示服务端只回了前 5 万条。
/// Directories 为 2026-10-21 新增：项目文件域返回；聊天/知识库域为 null。</summary>
public sealed record ChatFolderFilesResult(IReadOnlyList<ChatFolderFileItem> Files, bool Truncated,
    IReadOnlyList<ChatFolderDirItem>? Directories = null);
