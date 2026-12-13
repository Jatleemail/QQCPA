using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using QQCPA.FileServer;
using Xunit;

namespace QQCPA.UITests;

public class LocalFileReadTests : IDisposable
{
    private readonly string _root;

    public LocalFileReadTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "qqcpa-local-read-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(_root, "1"));
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { /* 尽力而为 */ }
    }

    private static byte[] Bytes(string value) => Encoding.UTF8.GetBytes(value);

    private string WriteProjectFile(string name, string content)
    {
        var path = Path.Combine(_root, "1", name);
        File.WriteAllBytes(path, Bytes(content));
        return path;
    }

    private static async Task<byte[]> ReadExactAsync(Stream stream, int count)
    {
        var buffer = new byte[count];
        var total = 0;
        while (total < count)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(total));
            if (read == 0) break;
            total += read;
        }
        return buffer[..total];
    }

    [Fact]
    public async Task LocalService_GetFileSize_ReturnsLength()
    {
        WriteProjectFile("a.bin", "abcde");
        var svc = new ChatUploadService(_root);

        Assert.Equal(5, await svc.GetFileSizeAsync(1, "a.bin"));
        Assert.Null(await svc.GetFileSizeAsync(1, "missing.bin"));
    }

    [Fact]
    public async Task LocalService_OpenRead_Full_ReturnsAllBytes()
    {
        WriteProjectFile("a.bin", "abcde");
        var svc = new ChatUploadService(_root);

        var opened = await svc.OpenReadAsync(1, "a.bin");

        Assert.NotNull(opened);
        Assert.Equal(5, opened!.Length);
        using var stream = opened.Stream;
        Assert.Equal("abcde", Encoding.UTF8.GetString(await ReadExactAsync(stream, 5)));
    }

    [Fact]
    public async Task LocalService_OpenRead_Range_StartsAtFirst()
    {
        WriteProjectFile("a.bin", "abcdef");
        var svc = new ChatUploadService(_root);

        var opened = await svc.OpenReadAsync(1, "a.bin", 2, 4);

        Assert.NotNull(opened);
        Assert.Equal(6, opened!.Length);
        using var stream = opened.Stream;
        Assert.Equal("cde", Encoding.UTF8.GetString(await ReadExactAsync(stream, 3)));
    }

    [Fact]
    public async Task Responder_Full_Returns200AndAllBytes()
    {
        var bytes = Bytes("abcdef");
        var ctx = new DefaultHttpContext { Response = { Body = new MemoryStream() } };

        var result = await FileDownloadResponder.SendAsync(ctx, "a.bin",
            () => Task.FromResult<long?>(bytes.Length),
            () => Task.FromResult<CosOpenReadResult?>(
                new CosOpenReadResult(new MemoryStream(bytes), bytes.Length)),
            (_, _) => Task.FromResult<CosOpenReadResult?>(null));

        Assert.Equal(200, ctx.Response.StatusCode);
        Assert.Equal(bytes.Length, ctx.Response.ContentLength);
        Assert.Equal(bytes, ((MemoryStream)ctx.Response.Body).ToArray());
        await result.ExecuteAsync(ctx);
    }

    [Fact]
    public async Task Responder_Range_Returns206AndExactBytes()
    {
        var bytes = Bytes("abcdef");
        var range = bytes[2..5];
        var ctx = new DefaultHttpContext { Response = { Body = new MemoryStream() } };
        ctx.Request.Headers.Range = "bytes=2-4";

        var result = await FileDownloadResponder.SendAsync(ctx, "a.bin",
            () => Task.FromResult<long?>(bytes.Length),
            () => Task.FromResult<CosOpenReadResult?>(null),
            (from, to) =>
            {
                Assert.Equal(2, from);
                Assert.Equal(4, to);
                return Task.FromResult<CosOpenReadResult?>(
                    new CosOpenReadResult(new MemoryStream(range), bytes.Length));
            });

        Assert.Equal(206, ctx.Response.StatusCode);
        Assert.Equal("bytes 2-4/6", ctx.Response.Headers.ContentRange.ToString());
        Assert.Equal(range, ((MemoryStream)ctx.Response.Body).ToArray());
        await result.ExecuteAsync(ctx);
    }

    [Fact]
    public async Task Responder_RangeStartBeyondLength_Returns416()
    {
        var bytes = Bytes("abcdef");
        var ctx = new DefaultHttpContext { Response = { Body = new MemoryStream() } };
        ctx.Request.Headers.Range = "bytes=10-";

        var result = await FileDownloadResponder.SendAsync(ctx, "a.bin",
            () => Task.FromResult<long?>(bytes.Length),
            () => Task.FromResult<CosOpenReadResult?>(null),
            (_, _) => Task.FromResult<CosOpenReadResult?>(null));

        Assert.Equal(416, ctx.Response.StatusCode);
        Assert.Equal("bytes */6", ctx.Response.Headers.ContentRange.ToString());
        await result.ExecuteAsync(ctx);
    }

    [Fact]
    public async Task Responder_Missing_Returns404()
    {
        var ctx = new DefaultHttpContext { Response = { Body = new MemoryStream() } };
        ctx.RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider();

        var result = await FileDownloadResponder.SendAsync(ctx, "missing.bin",
            () => Task.FromResult<long?>(null),
            () => Task.FromResult<CosOpenReadResult?>(null),
            (_, _) => Task.FromResult<CosOpenReadResult?>(null));

        await result.ExecuteAsync(ctx);
        Assert.Equal(404, ctx.Response.StatusCode);
    }
}
