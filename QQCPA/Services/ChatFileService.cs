using System;
using System.Collections.Generic;
using System.Configuration;
using System.IO;
using System.Linq;
using System.Net.Http;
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

    public ChatFileService()
    {
        var serverUrl = ConfigurationManager.AppSettings["ChatServerUrl"] ?? "http://localhost:5000";
        _http = new HttpClient { BaseAddress = new Uri(serverUrl), Timeout = TimeSpan.FromMinutes(30) };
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

    /// <summary>上传整个文件夹：每个文件以相对路径独立上传。</summary>
    public async Task UploadFolderAsync(int projectId, string folderPath,
        IProgress<(string Name, int Index, int Total, double Percent)>? progress = null, CancellationToken ct = default)
    {
        var files = Directory.EnumerateFiles(folderPath, "*", SearchOption.AllDirectories)
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (files.Count == 0) return;
        var folderName = Path.GetFileName(folderPath.TrimEnd('\\', '/'));
        for (var i = 0; i < files.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var file = files[i];
            var relative = folderName + "/" + Path.GetRelativePath(folderPath, file).Replace('\\', '/');
            var name = Path.GetFileName(file);
            var capturedName = name;
            var capturedIndex = i + 1;
            var capturedTotal = files.Count;
            await UploadFileAsync(projectId, relative, file,
                new Progress<double>(p => progress?.Report((capturedName, capturedIndex, capturedTotal, p))), ct);
        }
    }

    public async Task DownloadAsync(int projectId, string relativePath, string savePath, CancellationToken ct = default)
    {
        var escaped = string.Join("/", relativePath.Replace('\\', '/')
            .Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Select(Uri.EscapeDataString));
        var url = $"/api/chat/files/{projectId}/{escaped}";
        using var resp = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
        resp.EnsureSuccessStatusCode();
        var dir = Path.GetDirectoryName(savePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        await using var src = await resp.Content.ReadAsStreamAsync(ct);
        await using var dst = File.Create(savePath);
        await src.CopyToAsync(dst, ct);
    }

    private async Task<long> GetStatusAsync(string uploadId, CancellationToken ct)
    {
        var resp = await _http.GetAsync($"/api/chat/upload/status?uploadId={uploadId}", ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        return doc.RootElement.GetProperty("tempSize").GetInt64();
    }

    private async Task InitAsync(int projectId, string relativePath, long totalSize, CancellationToken ct)
    {
        var payload = JsonSerializer.Serialize(new { projectId, relativePath, fileName = Path.GetFileName(relativePath), totalSize });
        using var resp = await _http.PostAsync("/api/chat/upload/init",
            new StringContent(payload, System.Text.Encoding.UTF8, "application/json"), ct);
        resp.EnsureSuccessStatusCode();
    }

    private async Task PostChunkAsync(string uploadId, long offset, byte[] buffer, int count, CancellationToken ct)
    {
        var content = new ByteArrayContent(buffer, 0, count);
        using var resp = await _http.PostAsync($"/api/chat/upload/chunk?uploadId={uploadId}&offset={offset}", content, ct);
        if (resp.StatusCode == System.Net.HttpStatusCode.Conflict)
            throw new IOException("分片偏移冲突，请重试（自动续传）");
        resp.EnsureSuccessStatusCode();
    }

    private async Task<string> CompleteAsync(string uploadId, int projectId, string relativePath, long totalSize, CancellationToken ct)
    {
        var payload = JsonSerializer.Serialize(new { uploadId, projectId, relativePath, totalSize });
        using var resp = await _http.PostAsync("/api/chat/upload/complete",
            new StringContent(payload, System.Text.Encoding.UTF8, "application/json"), ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        return doc.RootElement.GetProperty("path").GetString()!;
    }
}
