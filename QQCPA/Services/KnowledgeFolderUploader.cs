using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace QQCPA.Services;

/// <summary>「上传文件夹」（spec 2026-10-04 §6.1）：沿本地相对目录逐级取/建字典节点（同名复用），
/// 文件走 /api/knowledge/* 分块通道落节点物理目录，再补 File_Management 记录。
///
/// 为什么是服务而不是留在 KnowledgeUploadTab 里：UserControl 必须跑在 UI 线程才构造得出来，
/// 而本机 FlaUI/UIA 点不动 DevExpress BarButtonItem，无法从界面触发——留在页面里就永远测不了。
/// 抽到这里可以直接后端直测（真库 + 真 FTP），保证「生产与直测走同一条」。
///
/// 单文件失败**不再中断整批**（原来一个文件抛异常，整个文件夹就停在那儿，且盘上文件与库里记录
/// 脱钩）：逐个 catch 记入 Failures，继续传后面的，最后一次性汇报。</summary>
public class KnowledgeFolderUploader
{
    /// <summary>单个文件的失败：本地路径 + 异常消息。</summary>
    public sealed record Failure(string LocalPath, string Error);

    /// <summary>结果：总文件数、成功数、失败清单（空表示全成）。Success = Failures.Count == 0。</summary>
    public sealed record Result(int Total, int Uploaded, IReadOnlyList<Failure> Failures)
    {
        public bool Success => Failures.Count == 0;
    }

    private readonly SageLightDbContext _db;
    private readonly FileService _fs;
    private readonly FileDictionaryService _dict;
    private readonly KnowledgeFileService _http;

    public KnowledgeFolderUploader(SageLightDbContext db, FileService fs,
        FileDictionaryService dict, KnowledgeFileService http)
    {
        _db = db;
        _fs = fs;
        _dict = dict;
        _http = http;
    }

    /// <summary>底层：把 folderPath 的内容传到 rootFolderId 节点**之内**（folderPath 自身的名字
    /// 不建节点）。用户点「上传文件夹」走的是 <see cref="UploadFolderTreeAsync"/>，它会先把文件夹
    /// 本身建好节点再把内容传进去。progress 按「已完成文件数」回调，供状态栏显示。</summary>
    public async Task<Result> UploadAsync(string folderPath, int rootFolderId,
        IProgress<(int Done, int Total)> progress = null, CancellationToken ct = default)
    {
        // 枚举放进 try：枚举本身也会抛（子目录无权限、路径过长），原来它在 try 之外，异常会绕过
        // catch 直接冒到 async void 处理器外面——连「上传失败」弹窗都不给。
        List<string> files;
        try
        {
            files = Directory.EnumerateFiles(folderPath, "*", SearchOption.AllDirectories).ToList();
        }
        catch (Exception ex)
        {
            throw new IOException($"无法读取文件夹「{folderPath}」：{ex.Message}", ex);
        }

        if (files.Count == 0)
            return new Result(0, 0, Array.Empty<Failure>());

        // nodeId → 物理目录：原来每个文件都跑一次 BuildFolderPath（全表读 + 父链走一遍），
        // 694 个文件就是 694 次全表查询。
        var dirCache = new Dictionary<int, string>();
        var failures = new List<Failure>();
        var done = 0;

        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var relDir = Path.GetRelativePath(folderPath, Path.GetDirectoryName(file)!)
                    .Replace('\\', '/');
                var nodeId = relDir == "."
                    ? rootFolderId
                    : EnsureChildNodes(rootFolderId, relDir.Split('/'));

                if (!dirCache.TryGetValue(nodeId, out var dir))
                    dirCache[nodeId] = dir = _fs.BuildFolderPath(nodeId);

                var rel = dir.TrimStart('/') + "/" + Path.GetFileName(file);
                await _http.UploadFileAsync(rel, file, ct: ct);
                KnowledgeFileRecords.UpsertRecord(_db, dir, Path.GetFileName(file),
                    new FileInfo(file).Length, Session.CurrentUser?.UserId ?? 0);
            }
            catch (Exception ex)
            {
                failures.Add(new Failure(file, ex.Message));
            }
            progress?.Report((++done, files.Count));
        }

        return new Result(files.Count, files.Count - failures.Count, failures);
    }

    /// <summary>整棵上传：**先按选中文件夹的名字在当前节点下取/建一个用户目录节点**，再把
    /// folderPath 的内容传进这个新节点。
    ///
    /// 老系统没有「上传文件夹」功能（上传只能多选文件，目录只能靠「新建」按钮产生），所以
    /// 「建自身节点」不是复刻，是 2026-10-09 用户明确要求的行为——先前 UploadAsync 直接传进
    /// 当前节点，实测把 AnimeProductionStudio 的内容（含 .git）整个摊进了「鉴证业务」节点。</summary>
    public async Task<Result> UploadFolderTreeAsync(string folderPath, int parentFolderId,
        IProgress<(int Done, int Total)> progress = null, CancellationToken ct = default)
    {
        var name = Path.GetFileName(folderPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (string.IsNullOrWhiteSpace(name))
            throw new IOException($"无法从路径「{folderPath}」取出文件夹名");

        var nodeId = _dict.EnsureUserFolder(name, parentFolderId);
        await _fs.CreateDirectoryAsync(_fs.BuildFolderPath(nodeId));
        return await UploadAsync(folderPath, nodeId, progress, ct);
    }

    /// <summary>沿相对段逐级取/建字典节点（同名复用），返回叶节点 ID。
    /// 根查询注意 ParentId 语义：根节点 ParentId 为 null 或 0，两种都要匹配。
    ///
    /// 复用只认 FileType='Folder' 的用户目录：按名字跨整棵树复用会把用户内容灌进业务字典目录
    /// （见 FileDictionaryRules 的说明）。同名业务节点存在时另建一个用户目录，业务分类不动。</summary>
    private int EnsureChildNodes(int rootId, string[] segments)
    {
        var parentId = rootId;
        foreach (var name in segments)
        {
            if (string.IsNullOrWhiteSpace(name)) continue;
            var existing = _db.SysFileDictionaries.AsNoTracking().FirstOrDefault(f =>
                f.FileType == FileDictionaryRules.UserFolderFileType &&
                (f.ParentId == parentId ||
                 (parentId == 0 && (f.ParentId == null || f.ParentId == 0))) &&
                f.Name == name);
            parentId = existing?.FileDictionaryId
                       ?? _dict.CreateFolder(name, parentId == 0 ? (int?)null : parentId);
        }
        return parentId;
    }
}
