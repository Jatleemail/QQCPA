using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace QQCPA.FileServer;

/// <summary>聊天文件分块上传的服务端存储逻辑，与 HTTP 层解耦。
/// 2026-11 COS 迁移（spec 2026-11-22）：Complete 双写——COS 为主存储，本地磁盘为尽力而为的灾备副本。</summary>
public class ChatUploadService
{
    /// <summary>Windows 绝对路径长度上限（32767）。相对路径本身超过它，加上聊天根前缀后必然超限，
    /// 永远不可能解析成合法文件路径，故在规范化阶段就拒绝。</summary>
    private const int MaxRelativePathLength = 32767;

    private readonly string _chatRoot;
    private readonly ICosStorage? _cos;
    /// <summary>COS 基键（全键前缀）：聊天 "QQCPA/Chat"、项目文件 "QQCPA/ProjectFiles"、知识库 "QQCPA"
    /// （知识库的 rel 本身以 Knowledge/ 开头）。null = 本地盘模式（仅旧测试/无 COS 配置时）。</summary>
    private readonly string? _cosBaseKey;

    /// <summary>无 projectId 的 HTTP 通道允许的顶层段（审查 I1 及其回归修复）。知识库实例的 COS 基键是
    /// "QQCPA"，rel 本身以这些业务根开头：Knowledge（知识库树）、MyFiles（个人文件），以及各业务
    /// FilePanel 的附件根 Customer/Finance/Personnel（FilePanel 经 FileService 走同一 HTTP 通道）。
    /// 其余域（尤其 Chat、ProjectFiles）与任意其它首段都必须拒绝，避免跨域读写/递归删除。</summary>
    private static readonly HashSet<string> AllowedChannelRoots = new(StringComparer.Ordinal)
    {
        "Knowledge", "MyFiles", "Customer", "Finance", "Personnel"
    };

    /// <summary>本地盘模式（无 COS）构造：供直接调用 ListFiles / 本地分支的旧调用方与
    /// ChatUploadEndpointTests 的反射测试使用。COS 相关方法在 _cos/_cosBaseKey 为 null 时
    /// 必须走本地分支或返回空，不得解引用空字段。</summary>
    public ChatUploadService(string chatRoot)
    {
        _chatRoot = chatRoot;
        Directory.CreateDirectory(Path.Combine(_chatRoot, "_temp"));
    }

    /// <summary>COS 双写模式：Complete 先上传 COS（主），成功后再落本地副本（尽力而为）。</summary>
    public ChatUploadService(string chatRoot, ICosStorage cos, string cosBaseKey)
    {
        _chatRoot = chatRoot;
        _cos = cos;
        _cosBaseKey = cosBaseKey;
        Directory.CreateDirectory(Path.Combine(_chatRoot, "_temp"));
    }

    /// <summary>规范化相对路径对应的 COS 全键（含基前缀，QQCPA/…）。</summary>
    private string CosKey(string rel) => $"{_cosBaseKey}/{rel}";

    /// <summary>确定性 uploadId：同 scope+相对路径+大小 → 同 uploadId（断点续传依赖）。</summary>
    public static string ComputeUploadId(string scope, string relativePath, long totalSize)
    {
        var input = $"{scope}|{relativePath}|{totalSize}";
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(bytes)[..32].ToLowerInvariant();
    }

    public static string ComputeUploadId(int projectId, string relativePath, long totalSize)
        => ComputeUploadId(projectId.ToString(), relativePath, totalSize);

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

    /// <summary>知识/附件 HTTP 通道（无 projectId）的路径校验（审查 I1 + 回归修复）：知识库实例的
    /// COS 基键是 "QQCPA"，rel 本身以业务根开头。若不限制首段，rel 可指向 Chat/ 或 ProjectFiles/，
    /// 从而跨域读写，甚至用 delete 递归删掉别的域。首段只允许 AllowedChannelRoots
    /// （Knowledge/MyFiles/Customer/Finance/Personnel，大小写严格对齐 COS 键）；
    /// 空路径同样非法（这些通道没有「根」这一文件语义）。
    /// 所有 knowledge 重载必须在产生任何 COS 或本地副作用之前调用本方法。</summary>
    private static string SanitizeKnowledgeRelativePath(string relativePath)
    {
        var rel = SanitizeRelativePath(relativePath);
        if (rel.Length == 0)
            throw new ArgumentException("相对路径不能为空", nameof(relativePath));
        return EnsureKnowledgeDomain(rel, nameof(relativePath));
    }

    /// <summary>通道首段校验（批量判存等已自行规范化的路径复用）。跨域直接抛 ArgumentException，
    /// 由端点折算为 400——不能让跨域路径悄悄降级成 invalid 后仍然放行。</summary>
    private static string EnsureKnowledgeDomain(string rel, string paramName)
    {
        var first = rel.Split('/', 2)[0];
        if (!AllowedChannelRoots.Contains(first))
            throw new ArgumentException(
                "相对路径必须以 Knowledge/MyFiles/Customer/Finance/Personnel 开头", paramName);
        return rel;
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

    /// <summary>无项目域（知识库）路径解析：相对路径直接相对存储根，包含性校验同 ResolveWithinProject。
    /// rel 为空时返回根本身（folder 端点列全树用）。所有拼接磁盘路径的入口统一走这里。
    /// 另拒绝首段为 "_temp"：knowledge 的根就是存储根本身，而构造器在根下建共享临时目录 _temp 存放
    /// 在途上传的分片。若不排除，下载/列举端点就能读到半成品 .part 或列目录（spec/审查 I1）。
    /// 只作用于本方法（knowledge 版）；项目/聊天域经 ResolveWithinProject，_temp 在那里是合法用户目录名。</summary>
    private string ResolveWithinRoot(string rel)
    {
        var root = Path.GetFullPath(_chatRoot);
        var firstSegment = rel.Split('/', 2)[0];
        if (firstSegment.Equals("_temp", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("相对路径不能指向共享临时目录", nameof(rel));
        var full = rel.Length == 0 ? root : Path.GetFullPath(Path.Combine(root, rel));
        if (!full.Equals(root, StringComparison.OrdinalIgnoreCase) &&
            !full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("解析后的路径超出存储根", nameof(rel));
        return full;
    }

    /// <summary>知识库初始化上传（spec 2026-10-04 §5）：scope 固定 "knowledge"，相对路径不能为空。
    /// 路径须落在 Knowledge/ 或 MyFiles/ 域内（审查 I1），且在写临时文件前校验。</summary>
    public ChatUploadInitResult Init(string relativePath, long totalSize)
    {
        var rel = SanitizeKnowledgeRelativePath(relativePath);
        var uploadId = ComputeUploadId("knowledge", rel, totalSize);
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

    /// <summary>知识库完成上传：校验长度后写 COS（主）+ 本地副本（尽力而为）。
    /// 域校验在读取分片/写 COS 之前完成（审查 I1）。</summary>
    public ChatUploadCompleteResult Complete(string uploadId, string relativePath, long totalSize)
    {
        var rel = SanitizeKnowledgeRelativePath(relativePath);
        var tempPath = GetTempPath(uploadId);
        if (!File.Exists(tempPath))
            throw new FileNotFoundException();
        var info = new FileInfo(tempPath);
        if (info.Length != totalSize)
            throw new InvalidDataException($"expected={totalSize}, actual={info.Length}");
        CompleteCore(tempPath, CosKey(rel), () => ResolveWithinRoot(rel));
        return new ChatUploadCompleteResult(rel, info.Length);
    }

    public string GetFileFullPath(string relativePath)
    {
        var rel = SanitizeKnowledgeRelativePath(relativePath);
        return ResolveWithinRoot(rel);
    }

    /// <summary>单个文件存在性：COS 模式查 COS 对象头（mkdir 标记对象不算文件）；
    /// 本地盘模式沿用磁盘判定。</summary>
    public async Task<bool> FileExistsAsync(string relativePath)
    {
        var rel = SanitizeKnowledgeRelativePath(relativePath);
        if (_cos is null || _cosBaseKey is null)
            return File.Exists(GetFileFullPath(rel));
        if (rel.EndsWith('/')) return false;   // 目录标记对象不是文件
        return await _cos.HeadObjectAsync($"{_cosBaseKey}/{rel}") is not null;
    }

    /// <summary>知识库批量存在性：单条坏路径降级 invalid，不拖垮整批（与项目版同取舍）。
    /// COS 模式按父目录前缀分组列举（≤200 个父目录）或全量列举，避免逐条 HeadObject。</summary>
    public Task<ChatExistsResult> GetExistingAsync(IEnumerable<string> relativePaths)
        => GetExistingCoreAsync(null, relativePaths);

    /// <summary>批量存在性的共同实现：projectId 为 null 时走知识库域（rel 直接拼基键）。</summary>
    private async Task<ChatExistsResult> GetExistingCoreAsync(int? projectId, IEnumerable<string> relativePaths)
    {
        var existing = new List<string>();
        var invalid = new List<string>();
        var normalized = new List<string>();

        foreach (var raw in relativePaths)
        {
            string rel;
            try
            {
                rel = SanitizeRelativePath(raw);
                if (rel.Length == 0) { invalid.Add(raw); continue; }
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
            {
                invalid.Add(raw);
                continue;
            }

            // 知识库域（无 projectId）额外限制首段（审查 I1）：跨域路径整批 400，不降级为 invalid。
            // 放在 try 之外，确保不会被上面的 per-path 容错吞掉。
            if (projectId is null) EnsureKnowledgeDomain(rel, nameof(relativePaths));

            if (rel.EndsWith('/')) { invalid.Add(raw); continue; }   // 标记对象 / 目录不是文件
            normalized.Add(rel);
        }
        if (normalized.Count == 0)
            return new ChatExistsResult(existing, invalid);

        // 本地盘模式（单参构造，无 COS）：逐个按磁盘存在性判定，不得解引用 _cos/_cosBaseKey。
        if (_cos is null || _cosBaseKey is null)
        {
            foreach (var rel in normalized)
            {
                try
                {
                    var full = projectId is null
                        ? ResolveWithinRoot(rel)
                        : ResolveWithinProject(projectId.Value, rel);
                    if (File.Exists(full)) existing.Add(rel);
                }
                catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
                {
                    invalid.Add(rel);
                }
            }
            return new ChatExistsResult(existing, invalid);
        }

        var scopeBase = projectId is null ? _cosBaseKey : $"{_cosBaseKey}/{projectId}";
        var present = await ListKeySetAsync(scopeBase, normalized);

        foreach (var rel in normalized)
        {
            if (present.Contains($"{scopeBase}/{rel}")) existing.Add(rel);
        }
        return new ChatExistsResult(existing, invalid);
    }

    /// <summary>把一批相对路径换算成「存在的 COS 键集合」。父目录数 ≤200 时逐父目录列举，
    /// 否则对整个域前缀做一次全量列举（2 万条仍只需 1-200 次 List 而非 2 万次 Head）。</summary>
    private async Task<HashSet<string>> ListKeySetAsync(string scopeBase, List<string> rels)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        var parents = rels
            .Select(r => { var i = r.LastIndexOf('/'); return i < 0 ? "" : r[..(i + 1)]; })
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (parents.Count <= 200)
        {
            foreach (var parent in parents)
            {
                var listed = await _cos!.ListAsync($"{scopeBase}/{parent}", null, 50000);
                foreach (var item in listed.Items) keys.Add(item.Key);
            }
            return keys;
        }

        var all = await _cos!.ListAsync($"{scopeBase}/", null, 50000);
        foreach (var item in all.Items) keys.Add(item.Key);
        return keys;
    }

    /// <summary>知识库物理目录清单（共享 Tab 浏览用）：语义与项目版 ListFiles 一致。
    /// COS 模式下列举 COS 键（递归；mkdir 标记对象归入目录项）。
    /// 无「列出知识库根」的合法调用方，空 prefix 与跨域首段一律拒绝（审查 I1）。</summary>
    public ChatFolderListResult ListFiles(string prefix, int max)
    {
        var rel = SanitizeKnowledgeRelativePath(prefix);
        if (_cos is not null && _cosBaseKey is not null)
        {
            var dirKey = rel.Length == 0 ? $"{_cosBaseKey}/" : $"{_cosBaseKey}/{rel}/";
            var cosResult = ListFromCos(dirKey, rel, max).GetAwaiter().GetResult();
            return new ChatFolderListResult(cosResult.Files, cosResult.Truncated, cosResult.Directories);
        }

        var root = ResolveWithinRoot(rel);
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

    /// <summary>知识库域创建目录（无 projectId；rel 本身以 Knowledge/… 开头）：
    /// 与项目域同约定，COS 上以 0 字节标记对象 "{rel}/" 表示空目录，本地目录为尽力而为副本。</summary>
    public string CreateDirectory(string relativePath)
    {
        var rel = SanitizeKnowledgeRelativePath(relativePath);
        // 先解析校验（拒绝跨域/_temp/越界）再落 COS：避免校验失败时留下半截标记对象。
        var full = ResolveWithinRoot(rel);
        if (_cos is not null && _cosBaseKey is not null)
            _cos.PutObjectAsync($"{_cosBaseKey}/{rel}/", new MemoryStream()).GetAwaiter().GetResult();
        try { Directory.CreateDirectory(full); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Local：目录就是主写入，失败必须让 /mkdir 报错。
            if (_cos is null || _cosBaseKey is null) throw;
            Console.Error.WriteLine($"本地 mkdir 失败(尽力而为, rel={rel}): {ex.Message}");
        }
        return rel;
    }

    /// <summary>知识库域删除：COS 为准，kind=file/folder/missing；本地副本尽力而为删除。
    /// 路径合法性与上传/下载同标准（含拒绝 _temp 首段）。</summary>
    public ProjectFilesDeleteResult Delete(string relativePath)
    {
        var rel = SanitizeKnowledgeRelativePath(relativePath);
        // 先解析校验（拒绝跨域/_temp/越界）再删 COS：避免校验失败时已经删掉对象。
        var full = ResolveWithinRoot(rel);
        if (_cos is not null && _cosBaseKey is not null)
            return DeleteFromCos($"{_cosBaseKey}/{rel}", () => full);

        if (File.Exists(full))
        {
            File.Delete(full);
            return new ProjectFilesDeleteResult("file", 1);
        }
        if (Directory.Exists(full))
        {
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

    /// <summary>校验完整性后写 COS（主）+ 本地副本（尽力而为），返回相对路径与大小。</summary>
    public ChatUploadCompleteResult Complete(string uploadId, int projectId, string relativePath, long totalSize)
    {
        var rel = SanitizeRelativePath(relativePath);
        var tempPath = GetTempPath(uploadId);
        if (!File.Exists(tempPath))
            throw new FileNotFoundException();
        var info = new FileInfo(tempPath);
        if (info.Length != totalSize)
            throw new InvalidDataException($"expected={totalSize}, actual={info.Length}");
        CompleteCore(tempPath, $"{_cosBaseKey}/{projectId}/{rel}", () => ResolveWithinProject(projectId, rel));
        return new ChatUploadCompleteResult(rel, info.Length);
    }

    /// <summary>Complete 的共同落点：COS 成功后本地 File.Move 尽力而为（磁盘满/杀软锁不阻断上传）；
    /// COS 失败直接上抛（.part 未动，客户端可重试）。cosKey 为完整 COS 键（含项目/域段）。</summary>
    private void CompleteCore(string tempPath, string cosKey, Func<string> resolveDest)
    {
        if (_cos is not null && _cosBaseKey is not null)
        {
            using var fs = File.OpenRead(tempPath);
            _cos.PutObjectAsync(cosKey, fs).GetAwaiter().GetResult();
        }
        try
        {
            var destPath = resolveDest();
            Directory.CreateDirectory(Path.GetDirectoryName(destPath)!);
            File.Move(tempPath, destPath, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Local 模式：File.Move 是主写入，失败必须让 /complete 报错，不能像 COS 灾备副本那样吞掉。
            if (_cos is null || _cosBaseKey is null) throw;
            Console.Error.WriteLine($"本地副本落盘失败(尽力而为, cosKey={cosKey}): {ex.Message}");
            // COS 已成功，本地 Move 失败时删除整份 .part，避免占满临时目录（客户端重发会重新分片）。
            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { /* 清理尽力而为 */ }
        }
    }

    public string GetFileFullPath(int projectId, string relativePath) =>
        ResolveWithinProject(projectId, SanitizeRelativePath(relativePath));

    // ---- 下载（Cos 主存储 / Local 本地盘，spec 2026-11-22 + 2026-12-14）----

    /// <summary>项目域文件大小；COS 模式查对象头，Local 模式查磁盘。不存在返回 null。
    /// 端点先取长度才能判定 Range 起点越界（416，Content-Range: bytes */len）。</summary>
    public Task<long?> GetFileSizeAsync(int projectId, string relativePath)
    {
        var rel = SanitizeRelativePath(relativePath);
        if (_cos is null)
            return GetFileSizeLocal(ResolveWithinProject(projectId, rel));
        return GetFileSizeCoreAsync($"{_cosBaseKey}/{projectId}/{rel}");
    }

    /// <summary>知识库域文件大小；不存在返回 null。跨域首段在访问存储前拒绝。</summary>
    public Task<long?> GetFileSizeAsync(string relativePath)
    {
        var rel = SanitizeKnowledgeRelativePath(relativePath);
        if (_cos is null)
            return GetFileSizeLocal(ResolveWithinRoot(rel));
        return GetFileSizeCoreAsync($"{_cosBaseKey}/{rel}");
    }

    private static Task<long?> GetFileSizeLocal(string fullPath)
        => Task.FromResult<long?>(File.Exists(fullPath) ? new FileInfo(fullPath).Length : null);

    private async Task<long?> GetFileSizeCoreAsync(string key)
    {
        if (_cos is null) return null;
        var head = await _cos.HeadObjectAsync(key);
        return head?.Size;
    }

    /// <summary>项目域打开全量读取流。不存在返回 null。</summary>
    public Task<CosOpenReadResult?> OpenReadAsync(int projectId, string relativePath)
    {
        var rel = SanitizeRelativePath(relativePath);
        if (_cos is null)
            return Task.FromResult(OpenReadLocal(ResolveWithinProject(projectId, rel), 0, -1));
        return OpenReadCoreAsync($"{_cosBaseKey}/{projectId}/{rel}", first: 0, last: -1);
    }

    /// <summary>知识库域打开全量读取流。不存在返回 null。跨域首段在访问存储前拒绝。</summary>
    public Task<CosOpenReadResult?> OpenReadAsync(string relativePath)
    {
        var rel = SanitizeKnowledgeRelativePath(relativePath);
        if (_cos is null)
            return Task.FromResult(OpenReadLocal(ResolveWithinRoot(rel), 0, -1));
        return OpenReadCoreAsync($"{_cosBaseKey}/{rel}", first: 0, last: -1);
    }

    /// <summary>项目域打开读取流：[first,last] 为闭区间（end=-1 表到末尾，超出末尾按末尾截断）。不存在返回 null。</summary>
    public Task<CosOpenReadResult?> OpenReadAsync(int projectId, string relativePath, long first, long last)
    {
        var rel = SanitizeRelativePath(relativePath);
        if (_cos is null)
            return Task.FromResult(OpenReadLocal(ResolveWithinProject(projectId, rel), first, last));
        return OpenReadCoreAsync($"{_cosBaseKey}/{projectId}/{rel}", first, last);
    }

    /// <summary>知识库域打开读取流（Range 语义同上）。不存在返回 null。跨域首段在访问存储前拒绝。</summary>
    public Task<CosOpenReadResult?> OpenReadAsync(string relativePath, long first, long last)
    {
        var rel = SanitizeKnowledgeRelativePath(relativePath);
        if (_cos is null)
            return Task.FromResult(OpenReadLocal(ResolveWithinRoot(rel), first, last));
        return OpenReadCoreAsync($"{_cosBaseKey}/{rel}", first, last);
    }

    /// <summary>本地盘读取：返回定位到 first 的 FileStream 与对象总长度；端点负责只拷贝请求的字节数。
    /// 空文件的全量读取返回 0 字节流；Range 起点越界返回 null（端点层已先判 416）。</summary>
    private static CosOpenReadResult? OpenReadLocal(string fullPath, long first, long last)
    {
        if (!File.Exists(fullPath)) return null;
        var length = new FileInfo(fullPath).Length;
        if (last >= 0 && first >= length) return null;

        var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read,
            81920, FileOptions.Asynchronous);
        stream.Seek(first, SeekOrigin.Begin);
        return new CosOpenReadResult(stream, length);
    }

    /// <summary>共同实现：HeadObject 取真实长度 → Get/GetRange。长度一并返回，端点据此写 Content-Length/Content-Range。
    /// COSXML 的 Head/Get 对 404 不抛异常（返回 httpCode），封装层已把「不存在」折算成 null。
    /// first &gt;= length 属于端点层的 416 分支；此处防御性返回 null（不发起注定失败的 Get）。</summary>
    private async Task<CosOpenReadResult?> OpenReadCoreAsync(string key, long first, long last)
    {
        if (_cos is null) return null;
        var head = await _cos.HeadObjectAsync(key);
        if (head is null) return null;
        var length = head.Size;

        Stream? stream;
        if (first <= 0 && last < 0)
        {
            stream = await _cos.GetObjectAsync(key);
        }
        else
        {
            if (first >= length) return null;
            var end = last < 0 || last >= length ? length - 1 : last;
            stream = await _cos.GetObjectRangeAsync(key, first, end);
        }
        return stream is null ? null : new CosOpenReadResult(stream, length);
    }

    /// <summary>项目域单文件存在性：COS 模式查 COS 对象头；本地盘模式沿用磁盘判定。</summary>
    public async Task<bool> FileExistsAsync(int projectId, string relativePath)
    {
        var rel = SanitizeRelativePath(relativePath);
        if (rel.Length == 0) return false;
        if (_cos is null || _cosBaseKey is null)
            return File.Exists(GetFileFullPath(projectId, rel));
        if (rel.EndsWith('/')) return false;
        return await _cos.HeadObjectAsync($"{_cosBaseKey}/{projectId}/{rel}") is not null;
    }

    /// <summary>项目域批量存在性：只回已存在的（规范化后的）相对路径；非法路径原样进 invalid。
    /// 单条坏路径不使整批失败——否则一条坏路径会把「694 个文件的续传判定」整批打成 400 从而卡死续传。
    /// 规范化与存在性判定包在同一处 per-path try 内：任何无法解析的路径（NUL、超长、盘符、..）
    /// 一律就地降级为 invalid，绝不让整批 500（spec §6.2）。</summary>
    public Task<ChatExistsResult> GetExistingAsync(int projectId, IEnumerable<string> relativePaths)
        => GetExistingCoreAsync(projectId, relativePaths);

    /// <summary>项目文件管理：创建目录（mkdir）。空目录是报告文件夹/通知的落点。
    /// 路径合法性与上传/下载同标准。COS 上以 0 字节标记对象 "{rel}/" 表示空目录（腾讯控制台同约定）；
    /// 本地目录为尽力而为的副本。</summary>
    public string CreateDirectory(int projectId, string relativePath)
    {
        var rel = SanitizeRelativePath(relativePath);
        if (rel.Length == 0) throw new ArgumentException("相对路径不能为空", nameof(relativePath));
        if (_cos is not null && _cosBaseKey is not null)
            _cos.PutObjectAsync($"{_cosBaseKey}/{projectId}/{rel}/", new MemoryStream()).GetAwaiter().GetResult();
        try { Directory.CreateDirectory(ResolveWithinProject(projectId, rel)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Local：目录就是主写入，失败必须让 /mkdir 报错。
            if (_cos is null || _cosBaseKey is null) throw;
            Console.Error.WriteLine($"本地 mkdir 失败(尽力而为, rel={rel}): {ex.Message}");
        }
        return rel;
    }

    /// <summary>列举 projectId/&lt;prefix&gt; 下的常规文件与目录（路径升序，递归）。
    /// 前缀不存在返回空清单，不抛异常。目录项让「新建后尚未上传文件」的空文件夹也能出现在文件面板里。
    /// COS 模式下列举 COS 键；本地盘模式沿用目录枚举。</summary>
    public ChatFolderListResult ListFiles(int projectId, string prefix, int max)
    {
        var rel = SanitizeRelativePath(prefix);
        if (_cos is not null && _cosBaseKey is not null)
        {
            var dirKey = rel.Length == 0 ? $"{_cosBaseKey}/{projectId}/" : $"{_cosBaseKey}/{projectId}/{rel}/";
            return ListFromCos(dirKey, rel, max).GetAwaiter().GetResult();
        }

        var root = ResolveWithinProject(projectId, rel);
        if (!Directory.Exists(root))
            return new ChatFolderListResult(Array.Empty<ChatFolderFile>(), false, Array.Empty<ChatFolderDir>());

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

        var dirPage = Directory.EnumerateDirectories(root, "*", options).Take(probe).ToList();
        var dirsTruncated = dirPage.Count > max;
        var directories = dirPage.Take(max)
            .OrderBy(d => d, StringComparer.OrdinalIgnoreCase)
            .Select(d => new ChatFolderDir(prefixPart + Path.GetRelativePath(root, d).Replace('\\', '/'),
                TryGetDirectoryTime(d)))
            .ToList();

        return new ChatFolderListResult(files, truncated || dirsTruncated, directories);
    }

    /// <summary>COS 版清单：递归列出 dirKey 下全部键（不含 delimiter，语义对齐本地递归枚举）。
    /// 键以 "/" 结尾的是 mkdir 标记对象，归入目录项；其余为文件。
    /// 目录集合 = 文件键的所有父路径 ∪ 标记键本身（每个中间层都算一个目录，同本地递归语义）。</summary>
    private async Task<ChatFolderListResult> ListFromCos(string dirKey, string rel, int max)
    {
        var probe = max < int.MaxValue ? max + 1 : 50000;
        var listed = await _cos!.ListAsync(dirKey, null, probe);
        var prefixPart = rel.Length == 0 ? "" : rel + "/";

        var fileRows = new List<ChatFolderFile>();
        var dirSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in listed.Items)
        {
            if (!item.Key.StartsWith(dirKey, StringComparison.Ordinal)) continue;
            var sub = item.Key[dirKey.Length..];
            if (sub.Length == 0) continue;

            if (item.Key.EndsWith('/'))
            {
                dirSet.Add(prefixPart + sub.TrimEnd('/'));
                AddParentDirs(dirSet, prefixPart, sub.TrimEnd('/'));
                continue;
            }
            fileRows.Add(new ChatFolderFile(prefixPart + sub, item.Size, item.LastModified));
            AddParentDirs(dirSet, prefixPart, sub);
        }

        var files = fileRows.OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase).Take(max).ToList();
        var directories = dirSet.OrderBy(d => d, StringComparer.OrdinalIgnoreCase).Take(max)
            .Select(d => new ChatFolderDir(d, null)).ToList();
        var truncated = fileRows.Count > max || dirSet.Count > max || listed.Truncated;
        return new ChatFolderListResult(files, truncated, directories);
    }

    /// <summary>COS 版删除：键存在（且不是目录标记）→ file；前缀下有对象 → folder（计数含标记对象）；
    /// 都没有 → missing。本地副本尽力而为删除（失败只记日志）。</summary>
    private ProjectFilesDeleteResult DeleteFromCos(string key, Func<string> localPath)
    {
        var head = _cos!.HeadObjectAsync(key).GetAwaiter().GetResult();
        if (head is not null && !key.EndsWith('/'))
        {
            _cos.DeleteObjectAsync(key).GetAwaiter().GetResult();
            TryDeleteLocal(localPath);
            return new ProjectFilesDeleteResult("file", 1);
        }

        var listed = _cos.ListAsync($"{key}/", null, 50000).GetAwaiter().GetResult();
        if (listed.Items.Count > 0)
        {
            var deleted = _cos.DeletePrefixAsync($"{key}/").GetAwaiter().GetResult();
            TryDeleteLocal(localPath);
            return new ProjectFilesDeleteResult("folder", deleted);
        }
        return new ProjectFilesDeleteResult("missing", 0);
    }

    /// <summary>删除本地副本（文件或目录），失败只记日志——COS 是唯一事实源。</summary>
    private static void TryDeleteLocal(Func<string> localPath)
    {
        try
        {
            var path = localPath();
            if (File.Exists(path)) File.Delete(path);
            else if (Directory.Exists(path)) Directory.Delete(path, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"本地删除失败(尽力而为): {ex.Message}");
        }
    }

    /// <summary>把 sub 路径的每一级父目录加入集合（不含自身文件名）。</summary>
    private static void AddParentDirs(HashSet<string> dirs, string prefixPart, string sub)
    {
        var idx = sub.LastIndexOf('/');
        while (idx > 0)
        {
            dirs.Add(prefixPart + sub[..idx]);
            idx = sub.LastIndexOf('/', idx - 1);
        }
    }

    private static DateTime? TryGetDirectoryTime(string path)
    {
        try { return Directory.GetLastWriteTimeUtc(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>删除单文件或递归删除文件夹（项目文件管理域专用；聊天域刻意不做删除）。
    /// 路径合法性由 SanitizeRelativePath + ResolveWithinProject 把关，与上传/下载同标准。
    /// 返回 kind：file/folder/missing（missing 幂等，不抛 404——删除已不存在的路径视为成功）。</summary>
    public ProjectFilesDeleteResult Delete(int projectId, string relativePath)
    {
        var rel = SanitizeRelativePath(relativePath);
        if (rel.Length == 0) throw new ArgumentException("相对路径不能为空", nameof(relativePath));
        if (_cos is not null && _cosBaseKey is not null)
            return DeleteFromCos($"{_cosBaseKey}/{projectId}/{rel}", () => ResolveWithinProject(projectId, rel));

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

/// <summary>下载读取结果：读取流 + 对象真实长度（Content-Length/Content-Range 用）。
/// 流 Dispose 时删除承载它的 COS 临时文件。</summary>
public sealed record CosOpenReadResult(Stream Stream, long Length);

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

/// <summary>文件夹清单中的目录项（camelCase：path/mtime）。空目录靠它出现在文件面板。</summary>
public record ChatFolderDir(string Path, DateTime? Mtime = null);

/// <summary>folder 响应（camelCase：files/directories/truncated）。
/// Directories 为 2026-10-21 新增：项目文件域返回；知识库域保持 null，兼容既有消费方。</summary>
public record ChatFolderListResult(IReadOnlyList<ChatFolderFile> Files, bool Truncated,
    IReadOnlyList<ChatFolderDir>? Directories = null);

/// <summary>delete 请求体（camelCase：projectId/relativePath）。</summary>
public record ProjectFilesDeleteRequest(int ProjectId, string RelativePath);

/// <summary>mkdir 请求体（camelCase：projectId/relativePath）。</summary>
public record ProjectFilesMkdirRequest(int ProjectId, string RelativePath);

/// <summary>delete 响应（camelCase：kind/deletedFiles）。kind：file/folder/missing。</summary>
public record ProjectFilesDeleteResult(string Kind, int DeletedFiles);

/// <summary>知识库 init 请求体（无 projectId，camelCase：relativePath/totalSize）</summary>
public record KnowledgeUploadInitRequest(string RelativePath, long TotalSize);

/// <summary>知识库 complete 请求体（camelCase：uploadId/relativePath/totalSize）</summary>
public record KnowledgeUploadCompleteRequest(string UploadId, string RelativePath, long TotalSize);

/// <summary>知识库 exists 请求体（camelCase：paths）</summary>
public record KnowledgeUploadExistsRequest(List<string> Paths);
