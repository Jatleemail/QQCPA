using System;
using System.IO;
using System.Linq;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 上传 / 下载 / 重名 端到端用例（后端服务直测）。
///
/// 背景：文件管理工具栏为 DevExpress BarButtonItem，其 ItemClick 无法被 FlaUI/UIA
/// 自动化触发（InvokePattern 空操作、合成鼠标与 LegacyIAccessible.DoDefaultAction 均不响应），
/// 故上传/下载/重名改为直接调用应用真正使用的 FileService + SageLightDbContext 进行
/// 真实端到端验证：真实知识库 HTTP 通道（localhost:5000 /api/knowledge/*，COS 存储）、
/// 真实数据库（sagelightdb）、真实文件（用户指定 Untitled-2.txt）、真实重名加数字逻辑。
/// 覆盖与 UI 点击完全相同的核心代码路径。前置：新版 FileServer 在线。
///
/// 自清理：所有上传集中在「服务体系」根目录（folderId=0），测试结束用 FileService.DeleteFileAsync
/// 删除本测试新增的 File_Management 记录与对应远程对象，不残留垃圾数据。
/// 2026-11-24 更正：本机探针实测 BarButtonItem 的 UIA Invoke 可触发 ItemClick（见 2026-11-24
/// 测试自动化计划「探针结果」节）；本用例保留服务层直测——上传/下载需真实 COS + DB 校验，
/// 直测不依赖文件对话框驱动，结果更稳定。
/// </summary>
[Collection("QQCPA Backend")]
public sealed class FileServiceE2ETests : IDisposable
{
    private readonly ITestOutputHelper _out;

    /// <summary>用户指定的真实上传文件。</summary>
    private const string UserFile = @"C:\Users\Administrator\Documents\Untitled-2.txt";

    private readonly FileService _fs;
    private readonly SageLightDbContext _db;
    private readonly string _tempDir;
    private readonly System.Collections.Generic.List<int> _createdFileIds = new();

    public FileServiceE2ETests(ITestOutputHelper output)
    {
        _out = output;
        // 测试宿主下注入连接串与 FTP 配置（见 TestConfigBootstrap），必须在 new DbContext/FileService 前
        TestConfigBootstrap.Ensure();

        _fs = new FileService();
        _db = new SageLightDbContext();

        _tempDir = Path.Combine(Path.GetTempPath(), "QQCPA_E2E", Guid.NewGuid().ToString("N").Substring(0, 8));
        Directory.CreateDirectory(_tempDir);

        // 以真实用户 liujw 作为上传人（FileService 取 Session.CurrentUser.UserId 写 CreateUserID）
        var liujw = _db.SysUsers.FirstOrDefault(u => u.LoginName == "liujw");
        if (liujw != null)
        {
            Session.CurrentUser = liujw;
            _out.WriteLine($"上传人: liujw (UserID={liujw.UserId}, Name={liujw.Name})");
        }
        else
        {
            _out.WriteLine("警告：未找到 liujw 用户，CreateUserID 将为 0");
        }
    }

    /// <summary>把真实文件上传到「服务体系」根目录，登记返回记录的 FileId 以便清理。</summary>
    private async System.Threading.Tasks.Task<FileManagement> UploadUserFileAsync()
    {
        var dir = _fs.BuildFolderPath(0); // 服务体系根 = /Knowledge/File/ServiceSystem
        var fileName = Path.GetFileName(UserFile);
        using var stream = File.OpenRead(UserFile);
        var record = await _fs.UploadToFolderAsync(stream, dir, fileName, 0);
        _createdFileIds.Add(record.FileId);
        return record;
    }

    [Fact(DisplayName = "TC-FILE-05 上传真实文件到服务体系根目录（HTTP+DB 校验）")]
    public async System.Threading.Tasks.Task TC_FILE_05_Upload()
    {
        Assert.True(File.Exists(UserFile), $"待上传文件不存在: {UserFile}");
        var expected = File.ReadAllBytes(UserFile);

        var record = await UploadUserFileAsync();
        _out.WriteLine($"上传返回：FileId={record.FileId}, Name={record.Name}, Path={record.Path}, FullPath={record.FullPath}");

        // 1) 返回记录字段正确
        Assert.True(record.FileId > 0, "未生成 FileID");
        Assert.Equal("/Knowledge/File/ServiceSystem", record.Path);
        Assert.Equal("txt", record.FileType);
        Assert.Equal(expected.Length, record.FileSize);

        // 2) 数据库确有该记录
        var dbRow = _db.FileManagements.FirstOrDefault(f => f.FileId == record.FileId);
        Assert.NotNull(dbRow);
        Assert.Equal(record.Name, dbRow!.Name);

        // 3) 远程对象真实存在且内容一致（HTTP 下载流校验）
        var remotePath = $"{record.Path}/{record.Name}";
        using var stream = await _fs.DownloadFileAsync(remotePath);
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        Assert.Equal(expected, ms.ToArray());
        _out.WriteLine("HTTP 下载字节一致 ✓");
    }

    [Fact(DisplayName = "TC-FILE-07 下载文件并按字节校验内容一致")]
    public async System.Threading.Tasks.Task TC_FILE_07_Download()
    {
        var expected = File.ReadAllBytes(UserFile);
        var record = await UploadUserFileAsync();

        // 通过 FileId 下载到本地（应用下载入口同款 API）
        var savePath = Path.Combine(_tempDir, "downloaded_" + record.Name);
        await _fs.DownloadFileAsync(record.FileId, savePath);

        Assert.True(File.Exists(savePath), "下载文件未落地本地");
        var downloaded = File.ReadAllBytes(savePath);
        Assert.Equal(expected, downloaded);
        _out.WriteLine($"下载落地 {savePath}，字节数 {downloaded.Length}，与原文件一致 ✓");
    }

    [Fact(DisplayName = "TC-FILE-08 重名文件上传自动加数字区分")]
    public async System.Threading.Tasks.Task TC_FILE_08_DuplicateRename()
    {
        var baseName = Path.GetFileNameWithoutExtension(UserFile); // Untitled-2
        var ext = Path.GetExtension(UserFile);                     // .txt

        // 连续上传同一文件两次
        var first = await UploadUserFileAsync();
        var second = await UploadUserFileAsync();
        _out.WriteLine($"第一次 Name={first.Name}；第二次 Name={second.Name}");

        // 第二次必定与已存在文件重名 → 名称应被加数字区分，且两条记录名称不同
        Assert.NotEqual(first.Name, second.Name);
        Assert.StartsWith(baseName, second.Name);
        Assert.EndsWith(ext, second.Name);
        Assert.Contains("(", second.Name); // 形如 Untitled-2(1).txt

        // 两个文件在远程存储上都真实存在
        foreach (var rec in new[] { first, second })
        {
            var exists = await _fs.DownloadFileAsync($"{rec.Path}/{rec.Name}");
            Assert.NotNull(exists);
            exists.Dispose();
        }
        _out.WriteLine($"重名加数字生效：{first.Name} 与 {second.Name} 共存 ✓");
    }

    /// <summary>删除本测试上传的所有文件（DB 记录 + 远程对象），不残留垃圾数据。</summary>
    public void Dispose()
    {
        foreach (var id in _createdFileIds)
        {
            try { _fs.DeleteFileAsync(id).GetAwaiter().GetResult(); }
            catch (Exception ex) { _out.WriteLine($"清理 FileId={id} 失败（已忽略）：{ex.Message}"); }
        }
        try { _db.Dispose(); } catch { }
        try { if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, true); } catch { }
    }
}
