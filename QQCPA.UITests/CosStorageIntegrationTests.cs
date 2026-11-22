using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using QQCPA.FileServer;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// CosStorageService 直连真实桶的集成测试（前缀 QQCPA/_test/，测完清理）。
/// 凭据取 QQCPA.FileServer/appsettings.local.json 的 Cos 节；缺失时跳过（本机无密钥的机器）。
/// </summary>
public class CosStorageIntegrationTests : IDisposable
{
    private const string TestPrefix = "QQCPA/_test";
    private readonly ITestOutputHelper _out;
    private static readonly Lazy<ICosStorage?> Storage = new(CreateStorage);

    private static ICosStorage? CreateStorage()
    {
        // 测试 bin → 仓库根/QQCPA.FileServer/；合并读 appsettings.json（Bucket/Region）与
        // appsettings.local.json（SecretId/SecretKey，不入库）
        var dir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../QQCPA.FileServer"));
        if (!File.Exists(Path.Combine(dir, "appsettings.json"))) return null;

        string? bucket = null, region = null, sid = null, skey = null;
        foreach (var name in new[] { "appsettings.json", "appsettings.local.json" })
        {
            var path = Path.Combine(dir, name);
            if (!File.Exists(path)) continue;
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            if (!doc.RootElement.TryGetProperty("Cos", out var cos)) continue;
            if (cos.TryGetProperty("Bucket", out var b) && b.GetString() is { } bv) bucket = bv;
            if (cos.TryGetProperty("Region", out var r) && r.GetString() is { } rv) region = rv;
            if (cos.TryGetProperty("SecretId", out var s) && s.GetString() is { } sv) sid = sv;
            if (cos.TryGetProperty("SecretKey", out var k) && k.GetString() is { } kv) skey = kv;
        }
        if (string.IsNullOrEmpty(bucket) || string.IsNullOrEmpty(region) ||
            string.IsNullOrEmpty(sid) || string.IsNullOrEmpty(skey))
            return null;
        return new CosStorageService(bucket, region, sid, skey);
    }

    public CosStorageIntegrationTests(ITestOutputHelper output) => _out = output;

    public void Dispose()
    {
        try { Storage.Value?.DeletePrefixAsync($"{TestPrefix}/").GetAwaiter().GetResult(); }
        catch (Exception ex) { _out.WriteLine($"清理失败(忽略): {ex.Message}"); }
    }

    /// <summary>取真实桶实例；无 Cos 配置时输出说明并由调用方 return（xunit 2.9 无动态 Skip）。</summary>
    private ICosStorage? GetStorageOrNull()
    {
        if (Storage.Value is null)
            _out.WriteLine("appsettings.local.json 无 Cos 配置：本机跳过真实桶集成测试（视为通过）");
        return Storage.Value;
    }

    [Fact(DisplayName = "COS-01 Put→Get→Head→Delete 往返")]
    public async Task PutGetRoundtrip()
    {
        var cos = GetStorageOrNull();
        if (cos is null) return;
        var key = $"{TestPrefix}/roundtrip/x.bin";
        var payload = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 };

        await cos.PutObjectAsync(key, new MemoryStream(payload));

        var head = await cos.HeadObjectAsync(key);
        Assert.NotNull(head);
        Assert.Equal(payload.Length, head!.Size);

        await using var stream = await cos.GetObjectAsync(key);
        Assert.NotNull(stream);
        using var ms = new MemoryStream();
        await stream!.CopyToAsync(ms);
        Assert.Equal(payload, ms.ToArray());

        await cos.DeleteObjectAsync(key);
        Assert.Null(await cos.HeadObjectAsync(key));
    }

    [Fact(DisplayName = "COS-02 List 分隔符：CommonPrefixes 与 Items")]
    public async Task ListDelimiter()
    {
        var cos = GetStorageOrNull();
        if (cos is null) return;
        await cos.PutObjectAsync($"{TestPrefix}/list/a/1.txt", new MemoryStream(new byte[] { 1 }));
        await cos.PutObjectAsync($"{TestPrefix}/list/a/2.txt", new MemoryStream(new byte[] { 2 }));
        await cos.PutObjectAsync($"{TestPrefix}/list/b/3.txt", new MemoryStream(new byte[] { 3 }));
        await cos.PutObjectAsync($"{TestPrefix}/list/top.txt", new MemoryStream(new byte[] { 4 }));

        // delimiter 语义（COS 标准）：子前缀折叠进 CommonPrefixes，Items 只含前缀直下的对象
        var result = await cos.ListAsync($"{TestPrefix}/list/", "/", 100);

        Assert.Contains($"{TestPrefix}/list/a/", result.CommonPrefixes);
        Assert.Contains($"{TestPrefix}/list/b/", result.CommonPrefixes);
        var item = Assert.Single(result.Items);
        Assert.Equal($"{TestPrefix}/list/top.txt", item.Key);
        Assert.Equal(1, item.Size);

        // 无 delimiter：全量平铺
        var flat = await cos.ListAsync($"{TestPrefix}/list/", null, 100);
        Assert.Equal(4, flat.Items.Count);
        Assert.Contains(flat.Items, i => i.Key == $"{TestPrefix}/list/b/3.txt");
    }

    [Fact(DisplayName = "COS-03 Range 读取与超长截断")]
    public async Task RangeRead()
    {
        var cos = GetStorageOrNull();
        if (cos is null) return;
        var key = $"{TestPrefix}/range/data.bin";
        var payload = Enumerable.Range(0, 10).Select(i => (byte)i).ToArray();
        await cos.PutObjectAsync(key, new MemoryStream(payload));

        await using var s1 = await cos.GetObjectRangeAsync(key, 3, 5);
        Assert.NotNull(s1);
        using var ms1 = new MemoryStream();
        await s1!.CopyToAsync(ms1);
        Assert.Equal(new byte[] { 3, 4, 5 }, ms1.ToArray());

        // last 超出对象末尾 → 截到末尾（HTTP bytes=3- 语义）
        await using var s2 = await cos.GetObjectRangeAsync(key, 3, 100);
        Assert.NotNull(s2);
        using var ms2 = new MemoryStream();
        await s2!.CopyToAsync(ms2);
        Assert.Equal(payload[3..], ms2.ToArray());

        Assert.Null(await cos.GetObjectRangeAsync($"{TestPrefix}/range/missing.bin", 0, 1));
    }

    [Fact(DisplayName = "COS-04 服务端 CopyObject")]
    public async Task CopyObject()
    {
        var cos = GetStorageOrNull();
        if (cos is null) return;
        var src = $"{TestPrefix}/copy/src.bin";
        var dst = $"{TestPrefix}/copy/dst.bin";
        var payload = new byte[] { 9, 8, 7 };
        await cos.PutObjectAsync(src, new MemoryStream(payload));

        await cos.CopyObjectAsync(src, dst);

        var head = await cos.HeadObjectAsync(dst);
        Assert.NotNull(head);
        Assert.Equal(payload.Length, head!.Size);
    }

    [Fact(DisplayName = "COS-05 Put 超 5GB 拒绝")]
    public async Task PutOver5GbRejected()
    {
        var cos = GetStorageOrNull();
        if (cos is null) return;
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            cos.PutObjectAsync($"{TestPrefix}/big/x.bin", new FakeLongStream(5L * 1024 * 1024 * 1024 + 1)));
    }

    [Fact(DisplayName = "COS-06 DeletePrefix 清空并计数")]
    public async Task DeletePrefixCounts()
    {
        var cos = GetStorageOrNull();
        if (cos is null) return;
        await cos.PutObjectAsync($"{TestPrefix}/delp/a.bin", new MemoryStream(new byte[] { 1 }));
        await cos.PutObjectAsync($"{TestPrefix}/delp/b.bin", new MemoryStream(new byte[] { 2 }));

        var deleted = await cos.DeletePrefixAsync($"{TestPrefix}/delp/");

        Assert.Equal(2, deleted);
        Assert.Null(await cos.HeadObjectAsync($"{TestPrefix}/delp/a.bin"));
        var after = await cos.ListAsync($"{TestPrefix}/delp/", null, 10);
        Assert.Empty(after.Items);
    }

    /// <summary>可 Seek 但不分配真实内存的长流：Length 直接报 5GB+1。</summary>
    private sealed class FakeLongStream(long length) : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => length;
        public override long Position { get; set; }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => 0;
        public override long Seek(long offset, SeekOrigin origin) => 0;
        public override void SetLength(long value) { }
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
