using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using QQCPA.FileServer;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// ListFiles / CreateDirectory / Delete 从 COS 读写（本地副本仍保留，读语义以 COS 为准）。
/// mkdir 在 COS 上以 0 字节标记对象 {path}/ 表示空目录。
/// </summary>
[Collection("QQCPA Cos")]
public class CosListMkdirDeleteTests : IDisposable
{
    private const string Base = "QQCPA/_test/list";
    private readonly ITestOutputHelper _out;
    private readonly string _localRoot;
    private readonly ICosStorage? _cos;

    public CosListMkdirDeleteTests(ITestOutputHelper output)
    {
        _out = output;
        _localRoot = Path.Combine(Path.GetTempPath(), "QQCPA_T", Guid.NewGuid().ToString("N"));
        _cos = CosTestConfig.CreateStorage(_out);
    }

    public void Dispose()
    {
        try { _cos?.DeletePrefixAsync($"{Base}/").GetAwaiter().GetResult(); }
        catch (Exception ex) { _out.WriteLine($"清理失败(忽略): {ex.Message}"); }
        try { Directory.Delete(_localRoot, true); } catch { }
    }

    private static MemoryStream B(int n) => new(Enumerable.Repeat((byte)7, n).ToArray());

    [Fact(DisplayName = "COS-LD-01 ListFiles 从 COS 列举文件与目录（标记对象不进 files）")]
    public async Task List_FromCos()
    {
        if (_cos is null) return;
        var svc = new ChatUploadService(_localRoot, _cos, Base);
        await _cos.PutObjectAsync($"{Base}/52987/p/a.txt", B(1));
        await _cos.PutObjectAsync($"{Base}/52987/p/sub/b.txt", B(2));
        await _cos.PutObjectAsync($"{Base}/52987/p/newdir/", new MemoryStream());

        var result = svc.ListFiles(52987, "p", 1000);

        var files = result.Files.Select(f => f.Path).OrderBy(x => x).ToList();
        _out.WriteLine($"files={string.Join(",", files)} dirs={string.Join(",", result.Directories?.Select(d => d.Path) ?? [])}");
        Assert.Equal(new[] { "p/a.txt", "p/sub/b.txt" }, files);
        var dirs = result.Directories!.Select(d => d.Path).ToList();
        Assert.Contains("p/newdir", dirs);
        Assert.Contains("p/sub", dirs);
        Assert.DoesNotContain(files, f => f.EndsWith('/'));
    }

    [Fact(DisplayName = "COS-LD-02 CreateDirectory 写 COS 标记对象 + 本地目录")]
    public async Task Mkdir_CreatesMarkerAndLocalDir()
    {
        if (_cos is null) return;
        var svc = new ChatUploadService(_localRoot, _cos, Base);

        var rel = svc.CreateDirectory(52987, "新建文件夹/子目录");

        Assert.Equal("新建文件夹/子目录", rel);
        var marker = await _cos.HeadObjectAsync($"{Base}/52987/新建文件夹/子目录/");
        Assert.NotNull(marker);
        Assert.Equal(0, marker!.Size);
        Assert.True(Directory.Exists(Path.Combine(_localRoot, "52987", "新建文件夹", "子目录")));

        var listed = svc.ListFiles(52987, "新建文件夹", 100);
        Assert.Contains(listed.Directories!, d => d.Path == "新建文件夹/子目录");
        Assert.Empty(listed.Files);
    }

    [Fact(DisplayName = "COS-LD-03 Delete 文件：COS 与本地都消失，kind=file")]
    public async Task Delete_File()
    {
        if (_cos is null) return;
        var svc = new ChatUploadService(_localRoot, _cos, Base);
        var init = svc.Init(52987, "del/x.txt", 3);
        await svc.AppendChunkAsync(init.UploadId, 0, B(3));
        svc.Complete(init.UploadId, 52987, "del/x.txt", 3);

        var result = svc.Delete(52987, "del/x.txt");

        Assert.Equal("file", result.Kind);
        Assert.Null(await _cos.HeadObjectAsync($"{Base}/52987/del/x.txt"));
        Assert.False(File.Exists(Path.Combine(_localRoot, "52987", "del", "x.txt")));
    }

    [Fact(DisplayName = "COS-LD-04 Delete 文件夹：递归删 COS 前缀，计数含标记对象")]
    public async Task Delete_Folder()
    {
        if (_cos is null) return;
        var svc = new ChatUploadService(_localRoot, _cos, Base);
        await _cos.PutObjectAsync($"{Base}/52987/gone/a.txt", B(1));
        await _cos.PutObjectAsync($"{Base}/52987/gone/sub/b.txt", B(2));

        var result = svc.Delete(52987, "gone");

        Assert.Equal("folder", result.Kind);
        Assert.Equal(2, result.DeletedFiles);
        var left = await _cos.ListAsync($"{Base}/52987/gone/", null, 100);
        Assert.Empty(left.Items);
    }

    [Fact(DisplayName = "COS-LD-05 Delete 不存在的路径：kind=missing 幂等")]
    public async Task Delete_Missing()
    {
        if (_cos is null) return;
        var svc = new ChatUploadService(_localRoot, _cos, Base);
        var result = svc.Delete(52987, "no/such/path");
        Assert.Equal("missing", result.Kind);
        Assert.Equal(0, result.DeletedFiles);
    }
}
