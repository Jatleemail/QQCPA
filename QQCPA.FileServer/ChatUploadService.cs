using System.Security.Cryptography;
using System.Text;

namespace QQCPA.FileServer;

/// <summary>聊天文件分块上传的服务端存储逻辑，与 HTTP 层解耦。</summary>
public class ChatUploadService
{
    private readonly string _chatRoot;

    public ChatUploadService(string chatRoot)
    {
        _chatRoot = chatRoot;
        Directory.CreateDirectory(Path.Combine(_chatRoot, "_temp"));
    }

    /// <summary>确定性 uploadId：同 projectId+相对路径+大小 → 同 uploadId（断点续传依赖）。</summary>
    public static string ComputeUploadId(int projectId, string relativePath, long totalSize)
    {
        var input = $"{projectId}|{relativePath}|{totalSize}";
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(bytes)[..32].ToLowerInvariant();
    }

    /// <summary>规范化相对路径：统一 /、去空段与 .。含 .. 段直接拒绝（防目录穿越），抛 ArgumentException。</summary>
    public static string SanitizeRelativePath(string relativePath)
    {
        var parts = (relativePath ?? "").Replace('\\', '/')
            .Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Any(p => p == ".."))
            throw new ArgumentException("相对路径不能包含 ..", nameof(relativePath));
        var clean = parts.Where(p => p != ".").ToArray();
        return string.Join('/', clean);
    }

    /// <summary>临时文件路径。uploadId 必须是 ComputeUploadId 产出的 32 位小写十六进制，
    /// 否则拼接进路径可造成目录穿越（../ 逃逸 _temp）。所有入口统一在此校验。</summary>
    public string GetTempPath(string uploadId)
    {
        if (uploadId is null || uploadId.Length != 32 ||
            !uploadId.All(c => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f')))
            throw new ArgumentException("非法 uploadId", nameof(uploadId));
        return Path.Combine(_chatRoot, "_temp", uploadId + ".part");
    }

    /// <summary>初始化上传：返回 uploadId 与已传字节数（用于续传）。tempSize>totalSize 视为损坏并重建。
    /// 文件不存在时创建空临时文件，否则首个分片（offset=0）会因找不到分片文件而失败。</summary>
    public ChatUploadInitResult Init(int projectId, string relativePath, long totalSize)
    {
        var rel = SanitizeRelativePath(relativePath);
        var uploadId = ComputeUploadId(projectId, rel, totalSize);
        var tempPath = GetTempPath(uploadId);
        var tempSize = File.Exists(tempPath) ? new FileInfo(tempPath).Length : 0;
        if (tempSize > totalSize)
        {
            File.Delete(tempPath);
            tempSize = 0;
        }
        if (!File.Exists(tempPath))
            File.Create(tempPath).Dispose();
        return new ChatUploadInitResult(uploadId, tempSize, totalSize, tempSize == totalSize);
    }

    public long GetTempSize(string uploadId)
    {
        var tempPath = GetTempPath(uploadId);
        return File.Exists(tempPath) ? new FileInfo(tempPath).Length : 0;
    }

    /// <summary>追加分片到临时文件。offset 必须等于当前大小（防乱序/重复）。
    /// FileStream 以 FileMode.Open 打开时位置为 0，需先移到末尾否则会覆盖已写数据。</summary>
    public async Task<long> AppendChunkAsync(string uploadId, long offset, Stream body)
    {
        var tempPath = GetTempPath(uploadId);
        if (!File.Exists(tempPath))
            throw new FileNotFoundException();
        await using var stream = new FileStream(tempPath, FileMode.Open, FileAccess.Write);
        if (stream.Length != offset)
            throw new InvalidOperationException(stream.Length.ToString());
        stream.Position = stream.Length;
        await body.CopyToAsync(stream);
        return stream.Length;
    }

    /// <summary>校验完整性后移动临时文件到最终路径，返回相对路径与大小。</summary>
    public ChatUploadCompleteResult Complete(string uploadId, int projectId, string relativePath, long totalSize)
    {
        var rel = SanitizeRelativePath(relativePath);
        var tempPath = GetTempPath(uploadId);
        if (!File.Exists(tempPath))
            throw new FileNotFoundException();
        var info = new FileInfo(tempPath);
        if (info.Length != totalSize)
            throw new InvalidDataException($"expected={totalSize}, actual={info.Length}");
        var destDir = Path.Combine(_chatRoot, projectId.ToString());
        var destPath = Path.Combine(destDir, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(destPath)!);
        File.Move(tempPath, destPath, overwrite: true);
        return new ChatUploadCompleteResult(rel, info.Length);
    }

    public string GetFileFullPath(int projectId, string relativePath) =>
        Path.Combine(_chatRoot, projectId.ToString(), SanitizeRelativePath(relativePath));

    public bool FileExists(int projectId, string relativePath) =>
        File.Exists(GetFileFullPath(projectId, relativePath));
}

/// <summary>init 请求体</summary>
public record ChatUploadInitRequest(int ProjectId, string RelativePath, string FileName, long TotalSize);

/// <summary>complete 请求体</summary>
public record ChatUploadCompleteRequest(string UploadId, int ProjectId, string RelativePath, long TotalSize);

/// <summary>init 响应（System.Text.Json camelCase：uploadId/tempSize/totalSize/complete）</summary>
public record ChatUploadInitResult(string UploadId, long TempSize, long TotalSize, bool Complete);

/// <summary>complete 响应（camelCase：path/size）</summary>
public record ChatUploadCompleteResult(string Path, long Size);
