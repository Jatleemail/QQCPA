using FluentFTP;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Configuration;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace QQCPA.Services;

public class FileService
{
    /// <summary>知识库根目录（对齐老系统 \Knowledge\File\ServiceSystem）</summary>
    public const string KnowledgeRoot = "/Knowledge/File/ServiceSystem";

    private readonly string _ftpHost;
    private readonly int _ftpPort;
    private readonly string _ftpUsername;
    private readonly string _ftpPassword;

    private readonly SageLightDbContext _db = new();

    public FileService()
    {
        _ftpHost = ConfigurationManager.AppSettings["FtpHost"] ?? "localhost";
        _ftpPort = int.TryParse(ConfigurationManager.AppSettings["FtpPort"], out var port) ? port : 21;
        _ftpUsername = ConfigurationManager.AppSettings["FtpUsername"] ?? "qqcpa";
        _ftpPassword = ConfigurationManager.AppSettings["FtpPassword"] ?? "qqcpa123";
    }

    private AsyncFtpClient CreateClient()
    {
        var client = new AsyncFtpClient(_ftpHost, _ftpUsername, _ftpPassword, _ftpPort);
        client.Config.ValidateAnyCertificate = true;
        return client;
    }

    /// <summary>
    /// 根据 Sys_FileDictionary 父链构建 FTP 目录路径，路径段使用 FileDictionaryID 数字，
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

    /// <summary>
    /// 在指定 FTP 目录下计算一个不重名的文件名：若已存在则追加 (1)、(2)…，对齐老系统重名处理需求。
    /// </summary>
    private async Task<string> GetUniqueRemoteFileNameAsync(AsyncFtpClient client, string dir, string fileName)
    {
        var baseName = Path.GetFileNameWithoutExtension(fileName);
        var ext = Path.GetExtension(fileName);
        var candidate = fileName;
        var index = 1;

        while (await client.FileExists($"{dir}/{candidate}"))
        {
            candidate = $"{baseName}({index}){ext}";
            index++;
        }

        return candidate;
    }

    /// <summary>
    /// 上传文件到指定目录（目录段已含 FileDictionaryID）。重名时自动加数字区分，不覆盖原文件。
    /// 返回写入数据库的 File_Management 记录（其 Name 为最终唯一名）。
    /// </summary>
    public async Task<FileManagement> UploadToFolderAsync(Stream stream, string remoteDir, string originalFileName, int folderId)
    {
        var dir = NormalizeDir(remoteDir);
        var ext = Path.GetExtension(originalFileName);

        using var client = CreateClient();
        await client.AutoConnect();

        await client.CreateDirectory(dir, true);

        var finalName = await GetUniqueRemoteFileNameAsync(client, dir, originalFileName);
        var remotePath = $"{dir}/{finalName}";

        stream.Position = 0;
        var status = await client.UploadStream(stream, remotePath, FtpRemoteExists.NoCheck, createRemoteDir: false);
        if (status != FtpStatus.Success)
            throw new Exception($"FTP 上传失败: {remotePath}");

        var record = new FileManagement
        {
            Name = finalName,
            Path = dir,
            FullPath = $"ftp://{_ftpHost}:{_ftpPort}{remotePath}",
            FileSize = (int)stream.Length,
            FileType = ext.TrimStart('.'),
            Keyword = folderId > 0 ? $"folderId={folderId}" : string.Empty,
            CreateTime = DateTime.Now,
            CreateUserId = Session.CurrentUser?.UserId ?? 0
        };

        _db.FileManagements.Add(record);
        await _db.SaveChangesAsync();
        return record;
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

    public async Task<Stream> DownloadFileAsync(string remotePath)
    {
        var ftpPath = remotePath.Replace('\\', '/');
        if (!ftpPath.StartsWith("/"))
            ftpPath = "/" + ftpPath;

        using var client = CreateClient();
        await client.AutoConnect();

        var memoryStream = new MemoryStream();
        var success = await client.DownloadStream(memoryStream, ftpPath);
        if (!success)
            throw new Exception($"FTP 下载失败: {ftpPath}");

        memoryStream.Position = 0;
        return memoryStream;
    }

    public async Task DownloadFileAsync(int fileId, string savePath)
    {
        var file = await _db.FileManagements.FindAsync(fileId)
            ?? throw new Exception("文件不存在");

        var remotePath = BuildRemotePath(file);
        await DownloadToFileAsync(remotePath, savePath);
    }

    private async Task DownloadToFileAsync(string remotePath, string localPath)
    {
        var ftpPath = remotePath.Replace('\\', '/');
        if (!ftpPath.StartsWith("/"))
            ftpPath = "/" + ftpPath;

        using var client = CreateClient();
        await client.AutoConnect();

        var status = await client.DownloadFile(localPath, ftpPath, FtpLocalExists.Overwrite);
        if (status != FtpStatus.Success)
            throw new Exception($"FTP 下载失败: {ftpPath}");
    }

    public async Task OpenFileAsync(int fileId)
    {
        var file = await _db.FileManagements.FindAsync(fileId)
            ?? throw new Exception("文件不存在");

        var remotePath = BuildRemotePath(file);
        var tempDir = Path.Combine(Path.GetTempPath(), "QQCPA");
        Directory.CreateDirectory(tempDir);
        var tempPath = Path.Combine(tempDir, file.Name);

        await DownloadToFileAsync(remotePath, tempPath);

        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = tempPath,
            UseShellExecute = true
        });
    }

    public async Task DeleteFileAsync(string remotePath)
    {
        var ftpPath = remotePath.Replace('\\', '/');
        if (!ftpPath.StartsWith("/"))
            ftpPath = "/" + ftpPath;

        using var client = CreateClient();
        await client.AutoConnect();

        try
        {
            await client.DeleteFile(ftpPath);
        }
        catch { /* FTP 删除为尽力而为 */ }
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
        catch { /* FTP 删除为尽力而为 */ }
    }

    /// <summary>在 FTP 上创建目录（用于新建文件夹，路径段为 FileDictionaryID）。</summary>
    public async Task CreateDirectoryAsync(string remoteDir)
    {
        var dir = NormalizeDir(remoteDir);
        using var client = CreateClient();
        await client.AutoConnect();
        await client.CreateDirectory(dir, true);
    }

    /// <summary>删除 FTP 目录（含子项），用于删除文件夹。</summary>
    public async Task DeleteDirectoryAsync(string remoteDir)
    {
        var dir = NormalizeDir(remoteDir);
        using var client = CreateClient();
        await client.AutoConnect();
        try
        {
            if (await client.DirectoryExists(dir))
                await client.DeleteDirectory(dir);
        }
        catch { /* 尽力而为 */ }
    }

    /// <summary>根据数据库记录拼出 FTP 远程路径：优先 Path + Name，回退 FullPath。</summary>
    private static string BuildRemotePath(FileManagement file)
    {
        if (!string.IsNullOrEmpty(file.Path))
        {
            var dir = file.Path.Replace('\\', '/').TrimEnd('/');
            return $"{dir}/{file.Name}";
        }
        if (!string.IsNullOrEmpty(file.FullPath))
        {
            // ftp://host:port/path → /path
            var idx = file.FullPath.IndexOf('/', file.FullPath.IndexOf("//", StringComparison.Ordinal) + 2);
            if (idx >= 0)
                return file.FullPath.Substring(idx);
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
