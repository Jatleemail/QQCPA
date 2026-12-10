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

/// <summary>知识库文件 HTTP 客户端（/api/knowledge/*，spec 2026-10-04 §5）：
/// 相对路径相对知识库根（如 "Knowledge/Share/xx.doc"），无 projectId 维度。
/// 只负责字节传输；File_Management 记录由 KnowledgeFileRecords / 页面负责。</summary>
public class KnowledgeFileService
{
    public const int ChunkSize = 4194304; // 4MB，对齐 File_ChunkSize
    private const int MaxRelativePathLength = 32767;
    private const string Api = "/api/knowledge";

    private readonly HttpClient _http;

    public KnowledgeFileService(string? serverUrl = null, HttpMessageHandler? handler = null)
    {
        var url = serverUrl ?? ConfigurationManager.AppSettings["ChatServerUrl"] ?? "http://localhost:5000";
        _http = handler is null
            ? new HttpClient { BaseAddress = new Uri(url), Timeout = TimeSpan.FromMinutes(30) }
            : new HttpClient(handler) { BaseAddress = new Uri(url), Timeout = TimeSpan.FromMinutes(30) };
    }

    public static string ComputeUploadId(string relativePath, long totalSize)
    {
        var input = $"knowledge|{relativePath}|{totalSize}";
        var bytes = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(bytes)[..32].ToLowerInvariant();
    }

    /// <summary>规范化相对路径（镜像服务端 SanitizeRelativePath：拒 ..、盘符、NUL、超长）。</summary>
    private static string SanitizeRelativePath(string relativePath)
    {
        var raw = relativePath ?? "";
        if (raw.Contains('\0'))
            throw new ArgumentException("相对路径不能包含 NUL", nameof(relativePath));
        var parts = raw.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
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

    /// <summary>上传单个文件（断点续传）。返回 (规范化相对路径, 字节数)。</summary>
    public async Task<(string Rel, long Size)> UploadFileAsync(string relativePath, string localPath,
        IProgress<double>? progress = null, CancellationToken ct = default)
    {
        relativePath = SanitizeRelativePath(relativePath);
        if (relativePath.Length == 0) throw new ArgumentException("相对路径不能为空", nameof(relativePath));
        var totalSize = new FileInfo(localPath).Length;
        var uploadId = ComputeUploadId(relativePath, totalSize);

        var tempSize = await GetStatusAsync(uploadId, ct);
        if (tempSize > totalSize || tempSize == 0)
        {
            await InitAsync(relativePath, totalSize, ct);
            tempSize = 0;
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

        var rel = await CompleteAsync(uploadId, relativePath, totalSize, ct);
        return (rel, totalSize);
    }

    /// <summary>单路径判存（上传重名检测用）：复用批量 exists 端点，只传 1 条。</summary>
    internal async Task<bool> ExistsAsync(string relativePath, CancellationToken ct = default)
    {
        var result = await GetExistingAsync(new[] { relativePath }, ct);
        return result.Existing.Count > 0;
    }

    public async Task<ChatUploadExistsResult> GetExistingAsync(IReadOnlyList<string> relPaths,
        CancellationToken ct = default)
    {
        if (relPaths.Count == 0)
            return new ChatUploadExistsResult(new HashSet<string>(StringComparer.OrdinalIgnoreCase), Array.Empty<string>());
        var payload = JsonSerializer.Serialize(new { paths = relPaths });
        using var resp = await _http.PostAsync($"{Api}/upload/exists",
            new StringContent(payload, System.Text.Encoding.UTF8, "application/json"), ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in doc.RootElement.GetProperty("existing").EnumerateArray())
            existing.Add(e.GetString()!);
        var invalid = doc.RootElement.GetProperty("invalid").EnumerateArray().Select(e => e.GetString()!).ToList();
        return new ChatUploadExistsResult(existing, invalid);
    }

    public async Task<ChatFolderFilesResult> ListFolderFilesAsync(string prefix, CancellationToken ct = default)
    {
        var escaped = string.Join("/", (prefix ?? "").Replace('\\', '/')
            .Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Select(Uri.EscapeDataString));
        using var resp = await _http.GetAsync($"{Api}/upload/folder?prefix={escaped}", ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        var list = new List<ChatFolderFileItem>();
        foreach (var f in doc.RootElement.GetProperty("files").EnumerateArray())
        {
            DateTime? mtime = null;
            if (f.TryGetProperty("mtime", out var m) && m.ValueKind == JsonValueKind.String
                && DateTime.TryParse(m.GetString(), System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.AssumeUniversal | System.Globalization.DateTimeStyles.AdjustToUniversal,
                    out var dt))
                mtime = dt;
            list.Add(new ChatFolderFileItem(f.GetProperty("path").GetString()!, f.GetProperty("size").GetInt64(), mtime));
        }
        return new ChatFolderFilesResult(list, doc.RootElement.GetProperty("truncated").GetBoolean());
    }

    /// <summary>下载到 savePath，Range 续传（206 追加 / 200 截断 / 416 视作完成，语义同 ChatFileService）。
    /// overwrite=true 时不做续传：先落同目录唯一临时文件，成功后再原子替换目标。否则已有文件长度会被
    /// 当成“已下载部分”（416 直接保留旧文件；206 旧字节 + 远程尾巴 → 损坏）。审查 I2。</summary>
    public async Task<long> DownloadToFileAsync(string relativePath, string savePath,
        IProgress<long>? progress = null, CancellationToken ct = default, bool overwrite = false)
    {
        var url = BuildDownloadUrl(relativePath);
        if (!overwrite)
            return await DownloadResumeAsync(url, relativePath, savePath, progress, ct);

        var fullSavePath = Path.GetFullPath(savePath);
        var saveDir = Path.GetDirectoryName(fullSavePath) ?? ".";
        Directory.CreateDirectory(saveDir);
        var tempPath = Path.Combine(saveDir,
            "." + Path.GetFileName(fullSavePath) + "." + Guid.NewGuid().ToString("N") + ".part");
        try
        {
            // 临时文件必然不存在 → 走全量下载（不带 Range）。
            await DownloadResumeAsync(url, relativePath, tempPath, progress, ct);
            File.Move(tempPath, fullSavePath, overwrite: true);
            return new FileInfo(fullSavePath).Length;
        }
        finally
        {
            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { /* 临时文件清理尽力而为 */ }
        }
    }

    private static string BuildDownloadUrl(string relativePath)
    {
        var escaped = string.Join("/", (relativePath ?? "").Replace('\\', '/')
            .Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Select(Uri.EscapeDataString));
        return $"{Api}/files/{escaped}";
    }

    /// <summary>当前实现语义：目标已存在则带 Range 续传。</summary>
    private async Task<long> DownloadResumeAsync(string url, string relativePath, string savePath,
        IProgress<long>? progress, CancellationToken ct)
    {
        var dir = Path.GetDirectoryName(savePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var existing = File.Exists(savePath) ? new FileInfo(savePath).Length : 0;

        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        if (existing > 0) req.Headers.Range = new RangeHeaderValue(existing, null);
        using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);

        if (resp.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
            return existing;
        try
        {
            resp.EnsureSuccessStatusCode();
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            // 404 说明服务器上没有该对象（DB 记录失配/文件已被删除）。直接把
            // "Response status code does not indicate success: 404" 抛给用户毫无意义。
            throw new FileNotFoundException(
                $"文件在服务器上已不存在（可能已被删除）：{relativePath}", relativePath, ex);
        }
        var append = existing > 0 && resp.StatusCode == HttpStatusCode.PartialContent;
        var written = append ? existing : 0;

        await using var src = await resp.Content.ReadAsStreamAsync(ct);
        await using var dst = new FileStream(savePath, append ? FileMode.Append : FileMode.Create, FileAccess.Write);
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

    /// <summary>创建目录（知识库域）：服务端以 0 字节标记对象 "{rel}/" 表示空目录。
    /// 返回服务端规范化后的相对路径（与上传/下载同口径）。</summary>
    public async Task<string> MkdirAsync(string relativePath, CancellationToken ct = default)
    {
        var payload = JsonSerializer.Serialize(new { relativePath });
        using var resp = await _http.PostAsync($"{Api}/mkdir",
            new StringContent(payload, System.Text.Encoding.UTF8, "application/json"), ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        return doc.RootElement.GetProperty("path").GetString()!;
    }

    /// <summary>删除文件或递归删除文件夹（知识库域）。missing 幂等（服务端不返回 404）：
    /// kind 为 file/folder/missing，deletedFiles 为实际删除的对象数。</summary>
    public async Task<ProjectFilesDeleteResult> DeleteAsync(string relativePath, CancellationToken ct = default)
    {
        var payload = JsonSerializer.Serialize(new { relativePath });
        using var resp = await _http.PostAsync($"{Api}/delete",
            new StringContent(payload, System.Text.Encoding.UTF8, "application/json"), ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        return new ProjectFilesDeleteResult(
            doc.RootElement.GetProperty("kind").GetString()!,
            doc.RootElement.GetProperty("deletedFiles").GetInt32());
    }

    private async Task<long> GetStatusAsync(string uploadId, CancellationToken ct)
    {
        using var resp = await _http.GetAsync($"{Api}/upload/status?uploadId={uploadId}", ct);
        if (resp.StatusCode == HttpStatusCode.NotFound) return 0;   // 尚未 init
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        return doc.RootElement.GetProperty("tempSize").GetInt64();
    }

    private async Task InitAsync(string relativePath, long totalSize, CancellationToken ct)
    {
        var payload = JsonSerializer.Serialize(new { relativePath, totalSize });
        using var resp = await _http.PostAsync($"{Api}/upload/init",
            new StringContent(payload, System.Text.Encoding.UTF8, "application/json"), ct);
        resp.EnsureSuccessStatusCode();
    }

    private async Task PostChunkAsync(string uploadId, long offset, byte[] buffer, int count, CancellationToken ct)
    {
        var content = new ByteArrayContent(buffer, 0, count);
        using var resp = await _http.PostAsync($"{Api}/upload/chunk?uploadId={uploadId}&offset={offset}", content, ct);
        if (resp.StatusCode == HttpStatusCode.Conflict)
            throw new IOException("分片偏移冲突，请重试（自动续传）");
        resp.EnsureSuccessStatusCode();
    }

    private async Task<string> CompleteAsync(string uploadId, string relativePath, long totalSize, CancellationToken ct)
    {
        var payload = JsonSerializer.Serialize(new { uploadId, relativePath, totalSize });
        using var resp = await _http.PostAsync($"{Api}/upload/complete",
            new StringContent(payload, System.Text.Encoding.UTF8, "application/json"), ct);
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        return doc.RootElement.GetProperty("path").GetString()!;
    }
}

/// <summary>delete 响应（camelCase：kind/deletedFiles），与服务端 ProjectFilesDeleteResult 同形。
/// kind：file/folder/missing。</summary>
public sealed record ProjectFilesDeleteResult(string Kind, int DeletedFiles);
