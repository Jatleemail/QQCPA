using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using QQCPA.FileServer;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// exists/FileExists 从 COS 判定（本地磁盘无文件也必须命中），
/// 并保留既有批量容错语义（坏路径进 invalid 不拖垮整批）。
/// </summary>
[Collection("QQCPA Cos")]
public class CosExistsTests : IDisposable
{
    private const string Base = "QQCPA/_test/exists";
    private readonly ITestOutputHelper _out;
    private readonly string _localRoot;
    private readonly ICosStorage? _cos;

    public CosExistsTests(ITestOutputHelper output)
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

    [Fact(DisplayName = "COS-EX-01 exists 只查 COS：本地无文件也命中")]
    public async Task Exists_HitsCosNotDisk()
    {
        if (_cos is null) return;
        var svc = new ChatUploadService(_localRoot, _cos, Base);
        await _cos.PutObjectAsync($"{Base}/52987/only-on-cos.txt", new MemoryStream(new byte[] { 1, 2 }));

        Assert.True(await svc.FileExistsAsync(52987, "only-on-cos.txt"));
        Assert.False(File.Exists(Path.Combine(_localRoot, "52987", "only-on-cos.txt")));
        Assert.False(await svc.FileExistsAsync(52987, "not-there.txt"));

        var batch = await svc.GetExistingAsync(52987, new[] { "only-on-cos.txt", "not-there.txt" });
        Assert.Single(batch.Existing);
        Assert.Equal("only-on-cos.txt", batch.Existing[0]);
        Assert.Empty(batch.Invalid);
    }

    [Fact(DisplayName = "COS-EX-02 批量 exists：坏路径进 invalid，不拖垮整批")]
    public async Task Exists_BatchMixedInvalid()
    {
        if (_cos is null) return;
        var svc = new ChatUploadService(_localRoot, _cos, Base);

        var good = Enumerable.Range(0, 100).Select(i => $"good/f{i:D3}.txt").ToList();
        foreach (var rel in good)
            await _cos.PutObjectAsync($"{Base}/52987/{rel}", new MemoryStream(new byte[] { 1 }));

        var paths = good.Concat(new[] { "../escape.txt", "C:/Windows/win.ini", "bad\0name.txt" }).ToList();
        var result = await svc.GetExistingAsync(52987, paths);

        Assert.Equal(100, result.Existing.Count);
        Assert.Equal(3, result.Invalid.Count);
        Assert.Contains("../escape.txt", result.Invalid);
    }

    [Fact(DisplayName = "COS-EX-03 mkdir 标记对象不算存在")]
    public async Task Exists_MarkerObjectNotVisible()
    {
        if (_cos is null) return;
        var svc = new ChatUploadService(_localRoot, _cos, Base);
        await _cos.PutObjectAsync($"{Base}/52987/emptydir/", new MemoryStream());

        Assert.False(await svc.FileExistsAsync(52987, "emptydir"));
        var batch = await svc.GetExistingAsync(52987, new[] { "emptydir", "emptydir/" });
        Assert.Empty(batch.Existing);
    }

    [Fact(DisplayName = "COS-EX-04 业务根 exists 走 COS：Knowledge/MyFiles/Customer/Finance/Personnel 允许，其余拒绝")]
    public async Task Exists_KnowledgeScope()
    {
        if (_cos is null) return;
        var svc = new ChatUploadService(_localRoot, _cos, Base);
        var allowed = new[] { "Knowledge/Share/a.doc", "MyFiles/1/p.doc",
            "Customer/Cust1/c.doc", "Finance/Invoice/f.doc", "Personnel/Employ/e.doc" };
        foreach (var rel in allowed)
            await _cos.PutObjectAsync($"{Base}/{rel}", new MemoryStream(new byte[] { 1 }));

        foreach (var rel in allowed)
            Assert.True(await svc.FileExistsAsync(rel), rel);
        Assert.False(await svc.FileExistsAsync("Knowledge/Share/b.doc"));

        // 审查 I1 回归：跨域/未知首段（Chat/ProjectFiles/Legacy/_test/空）在访问 COS 前拒绝
        foreach (var rel in new[] { "Chat/1/x.bin", "ProjectFiles/52987/x.bin",
                     "Legacy/1/x.bin", "_test/knowledge6/x.bin", "" })
            await Assert.ThrowsAsync<ArgumentException>(() => svc.FileExistsAsync(rel));
        await Assert.ThrowsAsync<ArgumentException>(() => svc.GetExistingAsync(new[] { "ProjectFiles/52987/x.bin" }));
        await Assert.ThrowsAsync<ArgumentException>(() => svc.GetExistingAsync(new[] { "Legacy/1/x.bin" }));
    }

    [Fact(DisplayName = "COS-EX-05 exists 批量 20000 条秒级返回")]
    public async Task Exists_Batch20kFast()
    {
        if (_cos is null) return;
        var svc = new ChatUploadService(_localRoot, _cos, Base);
        foreach (var rel in new[] { "big/a.txt", "big/sub/b.txt" })
            await _cos.PutObjectAsync($"{Base}/52987/{rel}", new MemoryStream(new byte[] { 1 }));

        // 20000 条中只 2 条真实存在，其余同父目录的假路径
        var paths = Enumerable.Range(0, 19998).Select(i => $"big/ghost{i}.txt")
            .Concat(new[] { "big/a.txt", "big/sub/b.txt" }).ToList();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var result = await svc.GetExistingAsync(52987, paths);
        sw.Stop();

        _out.WriteLine($"20000 条 exists 用时 {sw.ElapsedMilliseconds} ms");
        Assert.Equal(2, result.Existing.Count);
        Assert.Empty(result.Invalid);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(10), $"用时 {sw.ElapsedMilliseconds} ms 超过 10s");
    }
}
