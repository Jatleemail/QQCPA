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

    public async Task<FileManagement> UploadFileAsync(Stream stream, string remotePath)
    {
        var fileId = Guid.NewGuid().ToString();
        var ext = Path.GetExtension(remotePath);
        var ftpPath = remotePath.Replace('\\', '/');
        if (!ftpPath.StartsWith("/"))
            ftpPath = "/" + ftpPath;

        var name = Path.GetFileName(remotePath);

        using var client = CreateClient();
        await client.AutoConnect();

        var dir = ftpPath.Substring(0, ftpPath.LastIndexOf('/'));
        if (!string.IsNullOrEmpty(dir))
            await client.CreateDirectory(dir, true);

        stream.Position = 0;
        var status = await client.UploadStream(stream, ftpPath, FtpRemoteExists.Overwrite, createRemoteDir: false);

        if (status != FtpStatus.Success)
            throw new Exception($"FTP upload failed: {ftpPath}");

        var record = new FileManagement
        {
            Name = name,
            Path = ftpPath,
            FullPath = $"ftp://{_ftpHost}:{_ftpPort}{ftpPath}",
            FileSize = (int)stream.Length,
            FileType = ext.TrimStart('.'),
            Keyword = string.Empty,
            CreateTime = DateTime.Now,
            CreateUserId = Session.CurrentUser?.UserId ?? 0
        };

        _db.FileManagements.Add(record);
        await _db.SaveChangesAsync();
        return record;
    }

    public async Task<FileManagement> UploadFileAsync(string localPath, string module, int refId)
    {
        using var stream = File.OpenRead(localPath);

        var ext = Path.GetExtension(localPath);
        var fileId = Guid.NewGuid().ToString();
        var remotePath = $"/{module}/{refId}/{fileId}{ext}";

        using var client = CreateClient();
        await client.AutoConnect();

        var dir = $"/{module}/{refId}";
        await client.CreateDirectory(dir, true);

        var status = await client.UploadFile(localPath, remotePath, FtpRemoteExists.Overwrite, createRemoteDir: false);

        if (status != FtpStatus.Success)
            throw new Exception($"FTP upload failed: {remotePath}");

        var record = new FileManagement
        {
            Name = Path.GetFileName(localPath),
            Path = remotePath,
            FullPath = $"ftp://{_ftpHost}:{_ftpPort}{remotePath}",
            FileSize = (int)new FileInfo(localPath).Length,
            FileType = ext.TrimStart('.'),
            Keyword = $"module={module};refId={refId}",
            CreateTime = DateTime.Now,
            CreateUserId = Session.CurrentUser?.UserId ?? 0
        };

        _db.FileManagements.Add(record);
        await _db.SaveChangesAsync();
        return record;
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
            throw new Exception($"FTP download failed: {ftpPath}");

        memoryStream.Position = 0;
        return memoryStream;
    }

    public async Task DownloadFileAsync(int fileId, string savePath)
    {
        var file = await _db.FileManagements.FindAsync(fileId)
            ?? throw new Exception("File not found");

        await DownloadToFileAsync(file.Path ?? file.Name, savePath);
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
            throw new Exception($"FTP download failed: {ftpPath}");
    }

    public async Task OpenFileAsync(string remotePath)
    {
        var ftpPath = remotePath.Replace('\\', '/');
        if (!ftpPath.StartsWith("/"))
            ftpPath = "/" + ftpPath;

        var name = Path.GetFileName(remotePath);
        var tempDir = Path.Combine(Path.GetTempPath(), "QQCPA");
        Directory.CreateDirectory(tempDir);
        var tempPath = Path.Combine(tempDir, name);

        await DownloadToFileAsync(ftpPath, tempPath);

        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = tempPath,
            UseShellExecute = true
        });
    }

    public async Task OpenFileAsync(int fileId)
    {
        var file = await _db.FileManagements.FindAsync(fileId)
            ?? throw new Exception("File not found");

        var remotePath = file.Path ?? file.Name;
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
        catch { /* FTP delete is best-effort */ }
    }

    public async Task DeleteFileAsync(int fileId)
    {
        var file = await _db.FileManagements.FindAsync(fileId)
            ?? throw new Exception("File not found");

        _db.FileManagements.Remove(file);
        await _db.SaveChangesAsync();

        try
        {
            if (!string.IsNullOrEmpty(file.Path))
            {
                await DeleteFileAsync(file.Path);
            }
        }
        catch { /* FTP delete is best-effort */ }
    }

    public List<FileManagement> GetFiles(string module, int refId)
    {
        var keyword = $"module={module};refId={refId}";
        return _db.FileManagements
            .Where(f => f.Keyword != null && f.Keyword.Contains(keyword))
            .OrderByDescending(f => f.CreateTime)
            .ToList();
    }

    public List<FileManagement> GetMyFiles()
    {
        var userId = Session.CurrentUser?.UserId ?? 0;
        return _db.FileManagements
            .Where(f => f.CreateUserId == userId)
            .OrderByDescending(f => f.CreateTime)
            .ToList();
    }
}
