using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Services;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 「上传文件夹」端到端回归（真库 sagelightdb + 真 FTP localhost:21 + 真 HTTP localhost:5000）。
///
/// 走的是生产代码本身（KnowledgeFolderUploader），不是复刻一份循环——页面里的
/// UploadFolderAsync 就调它，所以这里断言的就是用户点「上传文件夹」时执行的代码。
///
/// 背景（2026-10-08 实测）：用户上传 AnimeProductionStudio 文件夹，第一个文件 .dockerignore
/// 就失败整批中断。根因是文件名派生的两个短列——File_Management.FileType nvarchar(10)、
/// Keyword nvarchar(50)——装不下扩展名 "dockerignore"(12) / "editorconfig"(12) /
/// "AnimeProductionStudio.MvcApplicationPartsAssemblyInfo"(53)，SQL Server 抛 8152 截断错误；
/// 且失败的实体会留在 ChangeTracker 上，让之后每个文件的 SaveChanges 都按同一条错误失败。
/// 本文件里的用例覆盖的正是这几类文件名。
///
/// 自清理：文件落在「服务体系」根（folderId=0）与一个唯一命名的子节点下，测试结束删除
/// File_Management 记录、字典节点与 FTP 文件/目录，不留垃圾。
/// 前置：FileServer 必须在跑（FTP 21 / HTTP 5000）——它不会自动拉起。
/// </summary>
[Collection("QQCPA Backend")]
public sealed class KnowledgeFolderUploadTests : IDisposable
{
    private readonly ITestOutputHelper _out;
    private readonly SageLightDbContext _db;
    private readonly FileService _fs = new();
    private readonly FileDictionaryService _dict = new();
    private readonly KnowledgeFileService _http = new();
    private readonly string _fixtureDir;
    private readonly string _subDirName;   // 唯一，避免误删已存在的同名节点
    /// <summary>用例建出来的用户目录节点（上传建的、或刻意造的），Dispose 里按 ID 统一清。</summary>
    private readonly List<int> _createdFolderIds = new();

    public KnowledgeFolderUploadTests(ITestOutputHelper output)
    {
        _out = output;
        TestConfigBootstrap.Ensure();
        _db = new SageLightDbContext();

        var liujw = _db.SysUsers.FirstOrDefault(u => u.LoginName == "liujw");
        if (liujw != null) Session.CurrentUser = liujw;

        _fixtureDir = Path.Combine(Path.GetTempPath(), "QQCPA_UploadFolder",
            Guid.NewGuid().ToString("N")[..8]);
        _subDirName = "probe-" + Guid.NewGuid().ToString("N")[..8];
        Directory.CreateDirectory(Path.Combine(_fixtureDir, _subDirName));
    }

    /// <summary>构造用户那次实际踩雷的文件名：两种超长扩展名 + 一种超长关键字 + 一个正常文件，
    /// 外加一个子目录里的文件（覆盖 EnsureChildNodes 建节点那段）。</summary>
    private void BuildFixture()
    {
        File.WriteAllText(Path.Combine(_fixtureDir, ".dockerignore"), "docker ignore rules");
        File.WriteAllText(Path.Combine(_fixtureDir, "x.editorconfig"), "root = true");
        File.WriteAllText(Path.Combine(_fixtureDir,
            "AnimeProductionStudio.MvcApplicationPartsAssemblyInfo.cs"), "// scaffold");
        File.WriteAllText(Path.Combine(_fixtureDir, "probe-normal.docx"), "doc body");
        File.WriteAllText(Path.Combine(_fixtureDir, _subDirName, "inner.txt"), "inner");
    }

    private int SubNodeId()
    {
        var node = _db.SysFileDictionaries.AsNoTracking()
            .FirstOrDefault(f => f.Name == _subDirName &&
                                 (f.ParentId == null || f.ParentId == 0));
        return node?.FileDictionaryId ?? 0;
    }

    private void TrackFolder(int id) { if (id > 0 && !_createdFolderIds.Contains(id)) _createdFolderIds.Add(id); }

    /// <summary>业务字典快照：FileType='ServiceSystem' 的全部节点（id/名/父/层级）。
    ///
    /// ProjectWindow.LoadLookupData 的服务类型下拉取 `FileType=='ServiceSystem' &amp;&amp; Level==2`、
    /// 子服务类型取「父在服务类型里的那些 ServiceSystem 节点」。这里连整个集合一起快照，比只比
    /// 两个下拉更严：上传要连业务字典一行都不许动。
    ///
    /// 刻意不含 isHaveSun：CreateFolder 会把父节点标上 isHaveSun=true，这是老系统同样有的行为
    /// （FileSearchPage.xaml.cs 的 `smm.isHaveSun = true`），且它不参与任何下拉的取值。</summary>
    private List<string> SnapshotServiceSystem() =>
        _db.SysFileDictionaries.AsNoTracking()
            .Where(f => f.FileType == "ServiceSystem")
            .OrderBy(f => f.FileDictionaryId)
            .ToList()
            .Select(f => $"{f.FileDictionaryId}|{f.Name}|{f.ParentId}|{f.Level}")
            .ToList();

    /// <summary>某个业务节点物理目录下现有的记录数（含子目录）。</summary>
    private int RowsUnder(string dir) =>
        _db.FileManagements.AsNoTracking()
            .Count(f => f.Path == dir || f.Path.StartsWith(dir + "/"));

    // ---------- 用例 ----------

    [Fact(DisplayName = "TC-KFU-01 上传文件夹：超长扩展名/超长关键字的文件都能传上去，不中断整批")]
    public async Task UploadFolder_LongExtensions_AllSucceed()
    {
        BuildFixture();
        var uploader = new KnowledgeFolderUploader(_db, _fs, _dict, _http);

        var result = await uploader.UploadAsync(_fixtureDir, 0);

        foreach (var f in result.Failures)
            _out.WriteLine($"失败：{f.LocalPath} -> {f.Error}");
        Assert.True(result.Success,
            $"有 {result.Failures.Count} 个文件失败：" +
            string.Join("; ", result.Failures.Select(f => $"{Path.GetFileName(f.LocalPath)}: {f.Error}")));
        Assert.Equal(5, result.Total);
        Assert.Equal(5, result.Uploaded);

        // 根目录 4 个文件的记录：Path 为服务体系根，且 FileType/Keyword 都被收敛进列容量
        var rootDir = _fs.BuildFolderPath(0);
        var rootRows = _db.FileManagements.Where(f => f.Path == rootDir).ToList();
        Assert.Equal(4, rootRows.Count);

        var dockerIgnore = rootRows.Single(r => r.Name == ".dockerignore");
        Assert.Equal("dockerigno", dockerIgnore.FileType);   // 12 字符被截到 10
        Assert.Equal("", dockerIgnore.Keyword);              // ".dockerignore" 整体算扩展名，无主名

        var editorConfig = rootRows.Single(r => r.Name == "x.editorconfig");
        Assert.Equal("editorconf", editorConfig.FileType);
        Assert.Equal("x", editorConfig.Keyword);

        var longName = rootRows.Single(r => r.Name.EndsWith("MvcApplicationPartsAssemblyInfo.cs"));
        Assert.Equal("cs", longName.FileType);
        Assert.Equal(50, longName.Keyword.Length);           // 53 字符被截到 50

        var normal = rootRows.Single(r => r.Name == "probe-normal.docx");
        Assert.Equal("docx", normal.FileType);
        Assert.Equal("probe-normal", normal.Keyword);

        // 全局不变式：这次写进去的每一行都不能超列容量（超了就是 8152 的种子）
        foreach (var row in rootRows)
        {
            Assert.True(row.FileType!.Length <= FileRecordText.FileTypeMaxLength,
                $"{row.Name} 的 FileType 超容量：{row.FileType}");
            Assert.True(row.Keyword!.Length <= FileRecordText.KeywordMaxLength,
                $"{row.Name} 的 Keyword 超容量：{row.Keyword}");
        }

        // 子目录：既建了字典节点，文件也落在该节点目录下
        var subNodeId = SubNodeId();
        Assert.True(subNodeId > 0, "子目录未建字典节点");
        var subDir = _fs.BuildFolderPath(subNodeId);
        var subRow = _db.FileManagements.FirstOrDefault(f => f.Path == subDir && f.Name == "inner.txt");
        Assert.NotNull(subRow);
        _out.WriteLine($"根目录 {rootDir}：4 条记录；子目录 {subDir}：inner.txt（nodeId={subNodeId}）");
    }

    [Fact(DisplayName = "TC-KFU-02 UpsertRecord 保存失败后不再毒化上下文（后续文件仍写得进去）")]
    public void UpsertRecord_FailedSave_DoesNotPoisonContext()
    {
        var dir = _fs.BuildFolderPath(0);
        try
        {
            // 文件名超过 Name 列容量（nvarchar(100)），必然触发 8152——这就是"一个坏文件"。
            // 用同一条 DbContext 继续写下一个文件，模拟上传循环；修好之前这里会连抛同一条错误。
            var tooLong = new string('n', 120) + ".txt";
            var ex = Assert.ThrowsAny<Exception>(() =>
                KnowledgeFileRecords.UpsertRecord(_db, dir, tooLong, 1, 211));
            _out.WriteLine($"第一条（预期失败）：{ex.Message}");

            var id = KnowledgeFileRecords.UpsertRecord(_db, dir, "after-failure.txt", 5, 211);
            Assert.True(id > 0);

            var row = _db.FileManagements.FirstOrDefault(f => f.FileId == id);
            Assert.NotNull(row);
            Assert.Equal("after-failure.txt", row!.Name);
            Assert.Equal("txt", row.FileType);
        }
        finally
        {
            // 只写库不落盘，清掉自己写的那一行（自建自清）
            var rows = _db.FileManagements
                .Where(f => f.Path == dir && f.Name == "after-failure.txt").ToList();
            _db.FileManagements.RemoveRange(rows);
            _db.SaveChanges();
        }
    }

    [Theory(DisplayName = "TC-KFU-03 FileRecordText 收敛规则")]
    [InlineData(".dockerignore", "dockerigno", "")]
    [InlineData("x.editorconfig", "editorconf", "x")]
    [InlineData("probe-normal.docx", "docx", "probe-normal")]
    [InlineData("noext", "", "noext")]
    public void FileRecordText_Clamps(string fileName, string expectType, string expectKeyword)
    {
        Assert.Equal(expectType, FileRecordText.FileTypeOf(fileName));
        Assert.Equal(expectKeyword, FileRecordText.KeywordOf(fileName));
    }

    [Fact(DisplayName = "TC-KFU-04 上传文件夹建同名节点，内容不摊进当前节点")]
    public async Task UploadFolderTree_CreatesOwnNode()
    {
        BuildFixture();
        var folderName = Path.GetFileName(_fixtureDir);   // 唯一名（Guid8），不会撞已有节点
        var uploader = new KnowledgeFolderUploader(_db, _fs, _dict, _http);

        var result = await uploader.UploadFolderTreeAsync(_fixtureDir, 0);

        foreach (var f in result.Failures)
            _out.WriteLine($"失败：{f.LocalPath} -> {f.Error}");
        Assert.True(result.Success, $"有 {result.Failures.Count} 个文件失败");
        Assert.Equal(5, result.Total);

        // 根下出现同名用户目录节点 —— 这就是用户要的「会创建 AnimeProductionStudio 这个文件夹」
        var node = _db.SysFileDictionaries.AsNoTracking()
            .FirstOrDefault(f => f.Name == folderName && f.FileType == "Folder");
        Assert.NotNull(node);
        TrackFolder(node!.FileDictionaryId);

        // 文件落在这个新节点里，而不是摊在服务体系根
        var nodeDir = _fs.BuildFolderPath(node.FileDictionaryId);
        Assert.Equal(4, _db.FileManagements.Count(f => f.Path == nodeDir));
        var rootDir = _fs.BuildFolderPath(0);
        Assert.Equal(0, _db.FileManagements.Count(f => f.Path == rootDir && f.Name == "probe-normal.docx"));
        _out.WriteLine($"新节点 #{node.FileDictionaryId}「{folderName}」→ {nodeDir}");
    }

    [Fact(DisplayName = "TC-KFU-05 上传同名文件夹不复用业务节点，服务类型/子服务类型一行不变")]
    public async Task UploadFolderTree_SameNameAsBusinessNode_DoesNotTouchIt()
    {
        var business = _db.SysFileDictionaries.AsNoTracking()
            .First(f => f.FileType == "ServiceSystem" && f.Name == "审计" && f.ParentId == 1);
        var before = SnapshotServiceSystem();
        var businessDir = _fs.BuildFolderPath(business.FileDictionaryId);
        var beforeRows = RowsUnder(businessDir);

        // 造一个叫「审计」的本地文件夹，传进「鉴证业务」(node 1)——同名复用若没收窄就会撞上
        // 服务类型节点 #5，把文件灌进业务分类的物理目录
        var dir = Path.Combine(_fixtureDir, "审计");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "probe-audit.docx"), "audit body");

        var uploader = new KnowledgeFolderUploader(_db, _fs, _dict, _http);
        var result = await uploader.UploadFolderTreeAsync(dir, 1);

        Assert.True(result.Success, string.Join("; ", result.Failures.Select(f => f.Error)));

        // 建出来的是一个全新的 Folder 节点，不是业务节点 #5
        var created = _db.SysFileDictionaries.AsNoTracking()
            .FirstOrDefault(f => f.Name == "审计" && f.ParentId == 1 && f.FileType == "Folder");
        Assert.NotNull(created);
        TrackFolder(created!.FileDictionaryId);
        Assert.NotEqual(business.FileDictionaryId, created.FileDictionaryId);

        // 业务节点的物理目录一分未增，业务字典逐行未变
        Assert.Equal(beforeRows, RowsUnder(businessDir));
        Assert.Equal(before, SnapshotServiceSystem());
        _out.WriteLine($"业务节点 #{business.FileDictionaryId}「审计」未受影响；新用户目录 #{created.FileDictionaryId}");
    }

    [Fact(DisplayName = "TC-KFU-06 DeleteFolder 拒绝业务字典节点")]
    public void DeleteFolder_RefusesBusinessNode()
    {
        var before = SnapshotServiceSystem();
        var auditId = _db.SysFileDictionaries.AsNoTracking()
            .First(f => f.FileType == "ServiceSystem" && f.Name == "审计" && f.ParentId == 1)
            .FileDictionaryId;

        var ex = Assert.Throws<InvalidOperationException>(() => _dict.DeleteFolder(auditId));

        _out.WriteLine(ex.Message);
        Assert.Contains("不能删除", ex.Message);
        Assert.Equal(before, SnapshotServiceSystem());   // 真的没删掉
    }

    [Fact(DisplayName = "TC-KFU-07 用户目录：同名复用 / 子孙集合 / 级联删除")]
    public void UserFolder_Lifecycle()
    {
        var name = "probe-t-" + Guid.NewGuid().ToString("N")[..6];
        var rootId = _dict.EnsureUserFolder(name, 0);
        Assert.True(rootId > 0);
        TrackFolder(rootId);

        // 同名同父 → 复用同一个节点（重复上传同一文件夹不造出一堆同名目录）
        Assert.Equal(rootId, _dict.EnsureUserFolder(name, 0));

        var childId = _dict.EnsureUserFolder("sub", rootId);
        var grandId = _dict.EnsureUserFolder("subsub", childId);

        var ids = _dict.GetSubtreeIds(rootId);
        Assert.Equal(3, ids.Count);
        Assert.Contains(rootId, ids);
        Assert.Contains(childId, ids);
        Assert.Contains(grandId, ids);

        // 面包屑：/服务体系/…（列表上方那一行显示的格式）
        Assert.Equal($"/服务体系/{name}", _dict.BuildDisplayPath(rootId));
        Assert.Equal($"/服务体系/{name}/sub/subsub", _dict.BuildDisplayPath(grandId));

        var deleted = _dict.DeleteFolder(rootId);
        Assert.Equal(3, deleted.Count);
        Assert.DoesNotContain(_dict.GetAll(), f => f.FileDictionaryId == rootId);
        _out.WriteLine($"#{rootId} 及其 {ids.Count - 1} 个子孙已级联删除");
    }

    // ---------- 清理 ----------

    public void Dispose()
    {
        try
        {
            // 用例建的整棵用户目录：物理路径要在删节点前算好
            foreach (var id in _createdFolderIds)
            {
                if (_db.SysFileDictionaries.AsNoTracking()
                        .All(f => f.FileDictionaryId != id)) continue;   // 用例自己已删（TC-KFU-07）

                var dir = _fs.BuildFolderPath(id);
                var dirs = _dict.GetSubtreeIds(id).Select(x => _fs.BuildFolderPath(x)).ToList();
                KnowledgeFileRecords.DeleteFolderRecords(_db, dir);
                _dict.DeleteFolder(id);
                foreach (var d in dirs)
                    _fs.DeleteDirectoryAsync(d).GetAwaiter().GetResult();
            }

            var rootDir = _fs.BuildFolderPath(0);
            // 根目录下本测试的 5 个文件（子目录文件随子目录清）
            foreach (var name in new[] { ".dockerignore", "x.editorconfig", "probe-normal.docx",
                "AnimeProductionStudio.MvcApplicationPartsAssemblyInfo.cs" })
            {
                var row = _db.FileManagements.FirstOrDefault(f => f.Path == rootDir && f.Name == name);
                if (row != null) _db.FileManagements.Remove(row);
                _fs.DeleteFileAsync($"{rootDir}/{name}").GetAwaiter().GetResult();
            }
            _db.SaveChanges();

            var subNodeId = SubNodeId();
            if (subNodeId > 0)
            {
                var subDir = _fs.BuildFolderPath(subNodeId);
                KnowledgeFileRecords.DeleteFolderRecords(_db, subDir);
                _fs.DeleteDirectoryAsync(subDir).GetAwaiter().GetResult();
                _dict.DeleteFolder(subNodeId);
            }

            Directory.Delete(_fixtureDir, recursive: true);
        }
        catch (Exception ex)
        {
            _out.WriteLine($"清理失败（需手工检查）：{ex.Message}");
        }
    }
}
