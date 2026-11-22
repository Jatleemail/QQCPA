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
/// ChatUploadService.Complete 双写（COS 主 + 本地灾备）直测。
/// 用真实 COS（QQCPA/_test/）与假 ICosStorage（故障注入）两种存储。
/// </summary>
[Collection("QQCPA Cos")]
public class ChatUploadCompleteCosTests : IDisposable
{
    private readonly ITestOutputHelper _out;
    private readonly string _localRoot;
    private readonly ICosStorage? _realCos;

    public ChatUploadCompleteCosTests(ITestOutputHelper output)
    {
        _out = output;
        _localRoot = Path.Combine(Path.GetTempPath(), "QQCPA_T", Guid.NewGuid().ToString("N"));
        _realCos = CosTestConfig.CreateStorage(_out);
    }

    public void Dispose()
    {
        try
        {
            if (_realCos is not null)
                _realCos.DeletePrefixAsync("QQCPA/_test/upload/").GetAwaiter().GetResult();
        }
        catch (Exception ex) { _out.WriteLine($"清理失败(忽略): {ex.Message}"); }
        try { Directory.Delete(_localRoot, true); } catch { }
    }

    private static MemoryStream Bytes(int count) => new(Enumerable.Range(0, count).Select(i => (byte)i).ToArray());

    [Fact(DisplayName = "COS-UP-01 Complete 双写：COS 与本地都有对象")]
    public async Task Complete_WritesCosAndLocal()
    {
        if (_realCos is null) return;
        var svc = new ChatUploadService(_localRoot, _realCos, "QQCPA/_test/upload");

        var init = svc.Init(52987, "报告/a.bin", 10);
        await svc.AppendChunkAsync(init.UploadId, 0, Bytes(10));
        var result = svc.Complete(init.UploadId, 52987, "报告/a.bin", 10);

        Assert.Equal(10, result.Size);
        var head = await _realCos.HeadObjectAsync("QQCPA/_test/upload/52987/报告/a.bin");
        Assert.NotNull(head);
        Assert.Equal(10, head!.Size);
        Assert.True(File.Exists(Path.Combine(_localRoot, "52987", "报告", "a.bin")));
    }

    [Fact(DisplayName = "COS-UP-02 knowledge 版 Complete 同样双写")]
    public async Task Complete_Knowledge_WritesCosAndLocal()
    {
        if (_realCos is null) return;
        var svc = new ChatUploadService(_localRoot, _realCos, "QQCPA/_test/upload");

        var init = svc.Init("Knowledge/File/ServiceSystem/2/68/b.bin", 5);
        await svc.AppendChunkAsync(init.UploadId, 0, Bytes(5));
        var result = svc.Complete(init.UploadId, "Knowledge/File/ServiceSystem/2/68/b.bin", 5);

        Assert.Equal(5, result.Size);
        var head = await _realCos.HeadObjectAsync("QQCPA/_test/upload/Knowledge/File/ServiceSystem/2/68/b.bin");
        Assert.NotNull(head);
        Assert.True(File.Exists(Path.Combine(_localRoot, "Knowledge", "File", "ServiceSystem", "2", "68", "b.bin")));
    }

    [Fact(DisplayName = "COS-UP-03 COS 失败：Complete 失败且 .part 保留可重试")]
    public async Task Complete_CosFailureKeepsTempFile()
    {
        var failer = new FakeCosStorage();
        var svc = new ChatUploadService(_localRoot, failer, "QQCPA/x");
        var init = svc.Init(1, "f.bin", 4);
        await svc.AppendChunkAsync(init.UploadId, 0, Bytes(4));

        var ex = Assert.ThrowsAny<Exception>(() => svc.Complete(init.UploadId, 1, "f.bin", 4));
        _out.WriteLine($"异常: {ex.Message}");
        // .part 未被消费：换成功存储重发 complete 仍可成功（客户端重试语义）
        if (_realCos is null) return;
        var realSvc = new ChatUploadService(_localRoot, _realCos, "QQCPA/_test/upload");
        var result = realSvc.Complete(init.UploadId, 1, "f.bin", 4);
        Assert.Equal(4, result.Size);
        Assert.NotNull(await _realCos.HeadObjectAsync("QQCPA/_test/upload/1/f.bin"));
    }

    [Fact(DisplayName = "COS-UP-04 本地副本失败：Complete 仍成功（尽力而为）")]
    public async Task LocalCopyFailure_StillSucceeds()
    {
        if (_realCos is null) return;
        var svc = new ChatUploadService(_localRoot, _realCos, "QQCPA/_test/upload");
        var rel = "locked/lock.bin";
        var init = svc.Init(52987, rel, 4);
        await svc.AppendChunkAsync(init.UploadId, 0, Bytes(4));

        // 预先占用本地目标文件（独占句柄），让 File.Move 失败
        var localPath = Path.Combine(_localRoot, "52987", "locked", "lock.bin");
        Directory.CreateDirectory(Path.GetDirectoryName(localPath)!);
        using (File.Create(localPath)) { }
        using (File.Open(localPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var result = svc.Complete(init.UploadId, 52987, rel, 4);
            Assert.Equal(4, result.Size);
        }
        Assert.NotNull(await _realCos.HeadObjectAsync("QQCPA/_test/upload/52987/locked/lock.bin"));
    }

    [Fact(DisplayName = "COS-UP-05 中文文件名双写与读回")]
    public async Task Complete_ChineseFileName()
    {
        if (_realCos is null) return;
        var svc = new ChatUploadService(_localRoot, _realCos, "QQCPA/_test/upload");
        var rel = "中文目录/测试文件（1）.docx";
        var init = svc.Init(52987, rel, 8);
        await svc.AppendChunkAsync(init.UploadId, 0, Bytes(8));
        svc.Complete(init.UploadId, 52987, rel, 8);

        Assert.NotNull(await _realCos.HeadObjectAsync($"QQCPA/_test/upload/52987/{rel}"));
        await using var s = await _realCos.GetObjectAsync($"QQCPA/_test/upload/52987/{rel}");
        using var ms = new MemoryStream();
        await s!.CopyToAsync(ms);
        Assert.Equal(8, ms.Length);
    }

    /// <summary>故障注入假存储：PutObjectAsync 抛 IOException，其余方法不可用。</summary>
    private sealed class FakeCosStorage : ICosStorage
    {
        public Task PutObjectAsync(string key, Stream content) => throw new IOException("COS 不可用（模拟）");
        public Task<Stream?> GetObjectAsync(string key) => throw new NotSupportedException();
        public Task<Stream?> GetObjectRangeAsync(string key, long first, long last) => throw new NotSupportedException();
        public Task<CosObjectHead?> HeadObjectAsync(string key) => throw new NotSupportedException();
        public Task<CosListResult> ListAsync(string prefix, string? delimiter, int maxKeys) => throw new NotSupportedException();
        public Task DeleteObjectAsync(string key) => throw new NotSupportedException();
        public Task<int> DeletePrefixAsync(string prefix) => throw new NotSupportedException();
        public Task CopyObjectAsync(string sourceKey, string destKey) => throw new NotSupportedException();
    }
}
