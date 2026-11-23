using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace QQCPA.Services;

/// <summary>
/// 文件服务：客户端统一走知识库 HTTP 通道（/api/knowledge/*，COS 存储），不再直连 FTP。
/// DB 里的 Path 仍是老系统的绝对形式（/Knowledge/File/ServiceSystem/{id}/…），
/// 调 HTTP 前去掉前导斜杠得到相对知识库根的 rel（Knowledge/...）。
/// </summary>
public class FileService
{
    /// <summary>知识库根目录（对齐老系统 \Knowledge\File\ServiceSystem）</summary>
    public const string KnowledgeRoot = "/Knowledge/File/ServiceSystem";

    private readonly KnowledgeFileService _http;
    private readonly SageLightDbContext _db;
    private readonly Action<string> _startProcess;

    public FileService() : this(new KnowledgeFileService(), new SageLightDbContext(), null) { }

    /// <summary>测试注入：HTTP 客户端（可带 mock handler）、DbContext 与“打开文件”启动器。
    /// 生产路径用无参构造，行为与字段初始化器完全一致。</summary>
    public FileService(KnowledgeFileService http, SageLightDbContext db, Action<string>? startProcess = null)
    {
        _http = http;
        _db = db;
        _startProcess = startProcess ?? (path => Process.Start(new ProcessStartInfo
        {
            FileName = path,
            UseShellExecute = true
        }));
    }

    /// <summary>
    /// 根据 Sys_FileDictionary 父链构建目录路径，路径段使用 FileDictionaryID 数字，
    /// 对齐老系统：/Knowledge/File/ServiceSystem/{id1}/{id2}/...
    /// folderId &lt;= 0 时返回知识库根。
    /// </summary>
    public string BuildFolderPath(int folderId)
    {
        if (folderId <= 0)
            return KnowledgeRoot;

        var segments = new List<string>();
        var all = _db.SysFileDictionaries.AsNoTracking().ToList();
        var current = all.FirstOrDefault(f => f.FileDictionaryId == folderId);
        var guard = 0;
        while (current != null && guard++ < 100)
        {
            segments.Insert(0, current.FileDictionaryId.ToString());
            if (current.ParentId == null || current.ParentId == 0)
                break;
            current = all.FirstOrDefault(f => f.FileDictionaryId == current.ParentId);
        }

        return segments.Count == 0
            ? KnowledgeRoot
            : KnowledgeRoot + "/" + string.Join("/", segments);
    }

    /// <summary>DB/调用方用的绝对路径 → HTTP 端点用的相对路径（去前导斜杠，统一正斜杠）。</summary>
    private static string ToRelative(string path)
    {
        var p = (path ?? "").Replace('\\', '/');
        return p.TrimStart('/');
    }

    /// <summary>在指定 HTTP 目录下计算一个不重名的文件名：若已存在则追加 (1)、(2)…，
    /// 对齐老系统重名处理需求。</summary>
    private async Task<string> GetUniqueRemoteFileNameAsync(string relDir, string fileName)
    {
        var baseName = Path.GetFileNameWithoutExtension(fileName);
        var ext = Path.GetExtension(fileName);
        var candidate = fileName;
        var index = 1;

        while (await _http.ExistsAsync(JoinRelative(relDir, candidate)))
        {
            candidate = $"{baseName}({index}){ext}";
            index++;
        }

        return candidate;
    }

    private static string JoinRelative(string relDir, string name) =>
        string.IsNullOrEmpty(relDir) ? name : relDir.TrimEnd('/') + "/" + name;

    /// <summary>
    /// 上传文件到指定目录（目录段已含 FileDictionaryID）。重名时自动加数字区分，不覆盖原文件。
    /// 流先落临时文件（HTTP 分块上传按文件路径读取），返回写入数据库的 File_Management 记录
    /// （其 Name 为最终唯一名）。
    /// </summary>
    public async Task<FileManagement> UploadToFolderAsync(Stream stream, string remoteDir, string originalFileName, int folderId)
    {
        var dir = NormalizeDir(remoteDir);
        var relDir = ToRelative(dir);

        var finalName = await GetUniqueRemoteFileNameAsync(relDir, originalFileName);
        var relPath = JoinRelative(relDir, finalName);

        var tempDir = Path.Combine(Path.GetTempPath(), "QQCPA");
        Directory.CreateDirectory(tempDir);
        var tempPath = Path.Combine(tempDir, Guid.NewGuid().ToString("N") + Path.GetExtension(originalFileName));
        try
        {
            await using (var file = File.Create(tempPath))
            {
                stream.Position = 0;
                await stream.CopyToAsync(file);
            }

            await _http.UploadFileAsync(relPath, tempPath);

            var record = new FileManagement
            {
                Name = finalName,
                Path = dir,
                FullPath = $"{dir}/{finalName}",
                FileSize = (int)Math.Min(new FileInfo(tempPath).Length, int.MaxValue),
                FileType = FileRecordText.FileTypeOf(finalName),
                Keyword = folderId > 0 ? $"folderId={folderId}" : string.Empty,
                CreateTime = DateTime.Now,
                CreateUserId = Session.CurrentUser?.UserId ?? 0
            };

            _db.FileManagements.Add(record);
            await _db.SaveChangesAsync();
            return record;
        }
        finally
        {
            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { /* 临时文件清理尽力而为 */ }
        }
    }

    private static string NormalizeDir(string dir)
    {
        var d = dir.Replace('\\', '/');
        if (!d.StartsWith("/"))
            d = "/" + d;
        if (d.Length > 1 && d.EndsWith("/"))
            d = d.TrimEnd('/');
        return d;
    }

    /// <summary>按远程路径下载成内存流（HTTP 先落临时文件，再读回内存）。</summary>
    public async Task<Stream> DownloadFileAsync(string remotePath)
    {
        var rel = ToRelative(remotePath);
        var tempDir = Path.Combine(Path.GetTempPath(), "QQCPA");
        Directory.CreateDirectory(tempDir);
        var tempPath = Path.Combine(tempDir, "dl-" + Guid.NewGuid().ToString("N"));
        try
        {
            await _http.DownloadToFileAsync(rel, tempPath);
            var memoryStream = new MemoryStream();
            await using (var file = File.OpenRead(tempPath))
                await file.CopyToAsync(memoryStream);
            memoryStream.Position = 0;
            return memoryStream;
        }
        finally
        {
            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { /* 尽力而为 */ }
        }
    }

    public async Task DownloadFileAsync(int fileId, string savePath)
    {
        var file = await _db.FileManagements.FindAsync(fileId)
            ?? throw new Exception("文件不存在");

        var remotePath = BuildRemotePath(file);
        // 必须覆盖目标文件：HTTP 下载是 Range 续传语义，直接写 savePath 会把已有文件长度当成
        // “已下载部分”——同长/更长时 416 直接成功返回旧文件，更短时旧字节 + 远程尾巴（损坏）。
        // FTP 时代是 FtpLocalExists.Overwrite。先下到同目录临时文件，成功后再原子替换；
        // 下载失败时保留用户原有文件。
        var fullSavePath = Path.GetFullPath(savePath);
        var saveDir = Path.GetDirectoryName(fullSavePath) ?? ".";
        var tempPath = Path.Combine(saveDir,
            "." + Path.GetFileName(fullSavePath) + "." + Guid.NewGuid().ToString("N") + ".part");
        try
        {
            await _http.DownloadToFileAsync(ToRelative(remotePath), tempPath);
            File.Move(tempPath, fullSavePath, overwrite: true);
        }
        finally
        {
            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { /* 尽力而为 */ }
        }
    }

    public async Task OpenFileAsync(int fileId)
    {
        var file = await _db.FileManagements.FindAsync(fileId)
            ?? throw new Exception("文件不存在");

        var remotePath = BuildRemotePath(file);
        // 每次打开用独立的临时子目录：HTTP 下载是 Range 续传语义，复用同名旧临时文件会把
        // 上次残留当成“已下载部分”，远程内容变了还会 416 直接返回旧文件（FTP 时代是覆盖写）。
        var tempDir = Path.Combine(Path.GetTempPath(), "QQCPA", "open-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        var tempPath = Path.Combine(tempDir, file.Name);

        await _http.DownloadToFileAsync(ToRelative(remotePath), tempPath);
        _startProcess(tempPath);
    }

    public async Task DeleteFileAsync(string remotePath)
    {
        try
        {
            await _http.DeleteAsync(ToRelative(remotePath));
        }
        catch { /* 远程删除为尽力而为（与 FTP 时代一致） */ }
    }

    public async Task DeleteFileAsync(int fileId)
    {
        var file = await _db.FileManagements.FindAsync(fileId)
            ?? throw new Exception("文件不存在");

        var remotePath = BuildRemotePath(file);

        _db.FileManagements.Remove(file);
        await _db.SaveChangesAsync();

        try
        {
            await DeleteFileAsync(remotePath);
        }
        catch { /* 远程删除为尽力而为 */ }
    }

    /// <summary>创建目录（用于新建文件夹，路径段为 FileDictionaryID）：服务端写 0 字节标记对象。</summary>
    public async Task CreateDirectoryAsync(string remoteDir)
    {
        var rel = ToRelative(NormalizeDir(remoteDir));
        if (rel.Length == 0) return;
        await _http.MkdirAsync(rel);
    }

    /// <summary>删除目录（含子项），用于删除文件夹；服务端按前缀递归删。</summary>
    public async Task DeleteDirectoryAsync(string remoteDir)
    {
        var rel = ToRelative(NormalizeDir(remoteDir));
        if (rel.Length == 0) return;
        try
        {
            await _http.DeleteAsync(rel);
        }
        catch { /* 尽力而为 */ }
    }

    /// <summary>根据数据库记录拼出远程路径：优先 Path + Name，回退 FullPath（兼容老 ftp:// 记录）。</summary>
    private static string BuildRemotePath(FileManagement file)
    {
        if (!string.IsNullOrEmpty(file.Path))
        {
            var dir = file.Path.Replace('\\', '/').TrimEnd('/');
            return $"{dir}/{file.Name}";
        }
        if (!string.IsNullOrEmpty(file.FullPath))
        {
            var fullPath = file.FullPath.Replace('\\', '/');
            if (fullPath.StartsWith("ftp://", StringComparison.OrdinalIgnoreCase))
            {
                // ftp://host:port/path → /path
                var idx = fullPath.IndexOf('/', fullPath.IndexOf("//", StringComparison.Ordinal) + 2);
                if (idx >= 0)
                    return fullPath.Substring(idx);
            }
            return fullPath.StartsWith("/") ? fullPath : "/" + fullPath;
        }
        return "/" + file.Name;
    }

    public List<FileManagement> GetMyFiles()
    {
        var userId = Session.CurrentUser?.UserId ?? 0;
        return _db.FileManagements
            .Where(f => f.CreateUserId == userId)
            .OrderByDescending(f => f.CreateTime)
            .ToList();
    }

    /// <summary>
    /// 兼容重载：按完整远程路径上传（如个人文件 /MyFiles/{userId}/{name}）。
    /// 同样应用重名加数字逻辑，不覆盖原文件。
    /// </summary>
    public async Task<FileManagement> UploadFileAsync(Stream stream, string remotePath)
    {
        var normalized = remotePath.Replace('\\', '/');
        if (!normalized.StartsWith("/"))
            normalized = "/" + normalized;

        var lastSlash = normalized.LastIndexOf('/');
        var dir = lastSlash > 0 ? normalized.Substring(0, lastSlash) : "/";
        var originalFileName = normalized.Substring(lastSlash + 1);

        return await UploadToFolderAsync(stream, dir, originalFileName, 0);
    }
}
