using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace QQCPA.FileServer;

/// <summary>聊天文件分块上传的服务端存储逻辑，与 HTTP 层解耦。</summary>
public class ChatUploadService
{
    /// <summary>Windows 绝对路径长度上限（32767）。相对路径本身超过它，加上聊天根前缀后必然超限，
    /// 永远不可能解析成合法文件路径，故在规范化阶段就拒绝。</summary>
    private const int MaxRelativePathLength = 32767;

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

    /// <summary>规范化相对路径：统一 /、去空段与 .。含 .. 段直接拒绝（防目录穿越）；
    /// 首段以盘符开头（如 C:、C:foo）同样拒绝——否则 Path.Combine 会视其为绝对路径而丢弃聊天根
    /// 前缀，导致任意宿主机目录被列目录/读取。抛 ArgumentException。
    /// 另拒绝 NUL 与超长：这两类在 Path.GetFullPath 处必抛（ArgumentException/PathTooLongException），
    /// 在此拦下才能让「坏路径 → invalid / 400」成为结构性保证，而不是靠调用方兜底。
    /// 首部 / 或 // 无需额外处理：空段被 RemoveEmptyEntries 丢掉后即成普通相对段。</summary>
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
        var joined = string.Join('/', clean);
        if (joined.Length > MaxRelativePathLength)
            throw new ArgumentException("相对路径过长", nameof(relativePath));
        return joined;
    }

    /// <summary>把规范化后的相对路径解析为 &lt;chatRoot&gt;/&lt;projectId&gt;/ 内的绝对路径，并做包含性校验：
    /// 结果必须「就等于项目根」（rel 为空的既有语义：列整个项目根）或以「项目根 + 目录分隔符」开头，
    /// 否则抛 ArgumentException。判定用字符串比较而非长度比较——长度相等不代表路径相同，
    /// 第二道防线不应依赖第一道防线（SanitizeRelativePath）来兜住这一点。
    /// 即便有路径绕过规范化，也无法借 Path.Combine 丢弃根前缀落到聊天根之外。
    /// 所有拼接磁盘路径的入口统一走这里。</summary>
    private string ResolveWithinProject(int projectId, string rel)
    {
        var projectRoot = Path.GetFullPath(Path.Combine(_chatRoot, projectId.ToString()));
        var full = Path.GetFullPath(Path.Combine(projectRoot, rel));
        if (!full.Equals(projectRoot, StringComparison.OrdinalIgnoreCase) &&
            !full.StartsWith(projectRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("解析后的路径超出聊天根", nameof(rel));
        return full;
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
        var destPath = ResolveWithinProject(projectId, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(destPath)!);
        File.Move(tempPath, destPath, overwrite: true);
        return new ChatUploadCompleteResult(rel, info.Length);
    }

    public string GetFileFullPath(int projectId, string relativePath) =>
        ResolveWithinProject(projectId, SanitizeRelativePath(relativePath));

    public bool FileExists(int projectId, string relativePath) =>
        File.Exists(GetFileFullPath(projectId, relativePath));

    /// <summary>批量存在性：只回已存在的（规范化后的）相对路径；非法路径原样进 invalid。
    /// 单条坏路径不使整批失败——否则一条坏路径会把「694 个文件的续传判定」整批打成 400 从而卡死续传。
    /// 规范化与存在性判定包在同一处 per-path try 内：存在性判定同属会抛的计算
    /// （FileExists → GetFileFullPath → Path.GetFullPath），无法解析的路径（NUL、超长 →
    /// PathTooLongException/IOException、盘符、..）一律就地降级为 invalid，绝不让整批 500（spec §6.2）。</summary>
    public ChatExistsResult GetExisting(int projectId, IEnumerable<string> relativePaths)
    {
        var existing = new List<string>();
        var invalid = new List<string>();
        foreach (var raw in relativePaths)
        {
            try
            {
                var rel = SanitizeRelativePath(raw);
                if (rel.Length == 0) { invalid.Add(raw); continue; }
                if (FileExists(projectId, rel)) existing.Add(rel);
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
            {
                invalid.Add(raw);
            }
        }
        return new ChatExistsResult(existing, invalid);
    }

    /// <summary>列举 chatRoot/&lt;projectId&gt;/&lt;prefix&gt; 下的常规文件（路径升序）。前缀不存在返回空清单，不抛异常。
    /// 只取前 max+1 条再排序，避免为一个 5 万条上限物化并排序整个子树；max+1 存在即为截断。
    /// IgnoreInaccessible=true：个别子目录不可列举不应让整个项目的续传清单整批失败。</summary>
    public ChatFolderListResult ListFiles(int projectId, string prefix, int max)
    {
        var rel = SanitizeRelativePath(prefix);
        var root = ResolveWithinProject(projectId, rel);
        if (!Directory.Exists(root))
            return new ChatFolderListResult(Array.Empty<ChatFolderFile>(), false);

        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.None,
            MatchType = MatchType.Simple
        };
        var probe = max < int.MaxValue ? max + 1 : max;
        var page = Directory.EnumerateFiles(root, "*", options).Take(probe).ToList();
        var truncated = page.Count > max;

        var prefixPart = rel.Length == 0 ? "" : rel + "/";
        var files = page.Take(max)
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .Select(f => new ChatFolderFile(prefixPart + Path.GetRelativePath(root, f).Replace('\\', '/'),
                TryGetFileLength(f), File.GetLastWriteTimeUtc(f)))
            .ToList();
        return new ChatFolderListResult(files, truncated);
    }

    /// <summary>删除单文件或递归删除文件夹（项目文件管理域专用；聊天域刻意不做删除）。
    /// 路径合法性由 SanitizeRelativePath + ResolveWithinProject 把关，与上传/下载同标准。
    /// 返回 kind：file/folder/missing（missing 幂等，不抛 404——删除已不存在的路径视为成功）。</summary>
    public ProjectFilesDeleteResult Delete(int projectId, string relativePath)
    {
        var rel = SanitizeRelativePath(relativePath);
        if (rel.Length == 0) throw new ArgumentException("相对路径不能为空", nameof(relativePath));
        var full = ResolveWithinProject(projectId, rel);
        if (File.Exists(full))
        {
            File.Delete(full);
            return new ProjectFilesDeleteResult("file", 1);
        }
        if (Directory.Exists(full))
        {
            // 计数须与 ListFiles 的清单语义一致（AttributesToSkip=None，隐藏/系统文件也列出来）：
            // EnumerationOptions 默认跳过 Hidden|System，会让「清单 N 行、删完报 N-1」对不上账——
            // 而这些文件同样被 Directory.Delete 删掉。IgnoreInaccessible=true：个别子目录不可列举
            // 不应让整个删除请求 500（与 ListFiles 同理）。仅计数口径变化，删除行为不变。
            var options = new EnumerationOptions
            {
                RecurseSubdirectories = true,
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.None,
                MatchType = MatchType.Simple
            };
            var count = Directory.EnumerateFiles(full, "*", options).Count();
            Directory.Delete(full, true);
            return new ProjectFilesDeleteResult("folder", count);
        }
        return new ProjectFilesDeleteResult("missing", 0);
    }

    /// <summary>文件长度；枚举与读取之间文件被删除或不可访问时返回 0 而非抛出——
    /// 单个瞬时文件不应把整份清单打成 500。</summary>
    private static long TryGetFileLength(string path)
    {
        try { return new FileInfo(path).Length; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            return 0;
        }
    }
}

/// <summary>init 请求体</summary>
public record ChatUploadInitRequest(int ProjectId, string RelativePath, string FileName, long TotalSize);

/// <summary>complete 请求体</summary>
public record ChatUploadCompleteRequest(string UploadId, int ProjectId, string RelativePath, long TotalSize);

/// <summary>init 响应（System.Text.Json camelCase：uploadId/tempSize/totalSize/complete）</summary>
public record ChatUploadInitResult(string UploadId, long TempSize, long TotalSize, bool Complete);

/// <summary>complete 响应（camelCase：path/size）</summary>
public record ChatUploadCompleteResult(string Path, long Size);

/// <summary>exists 请求体（camelCase：projectId/paths）</summary>
public record ChatUploadExistsRequest(int ProjectId, List<string> Paths);

/// <summary>exists 响应（camelCase：existing/invalid）</summary>
public record ChatExistsResult(IReadOnlyList<string> Existing, IReadOnlyList<string> Invalid);

/// <summary>文件夹清单一行（camelCase：path/size/mtime）。mtime 为 2026-09-16 文件管理面板新增；
/// 聊天端点同步返回但聊天 UI 不消费——加字段向后兼容，避免两份清单代码分叉。</summary>
public record ChatFolderFile(string Path, long Size, DateTime? Mtime = null);

/// <summary>folder 响应（camelCase：files/truncated）</summary>
public record ChatFolderListResult(IReadOnlyList<ChatFolderFile> Files, bool Truncated);

/// <summary>delete 请求体（camelCase：projectId/relativePath）。</summary>
public record ProjectFilesDeleteRequest(int ProjectId, string RelativePath);

/// <summary>delete 响应（camelCase：kind/deletedFiles）。kind：file/folder/missing。</summary>
public record ProjectFilesDeleteResult(string Kind, int DeletedFiles);
