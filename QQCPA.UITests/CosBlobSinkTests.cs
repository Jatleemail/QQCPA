using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using QQCPA.CosMigrator;
using Xunit;

namespace QQCPA.UITests;

public class CosBlobSinkTests : IDisposable
{
    private readonly string _root;
    private readonly string _file;

    public CosBlobSinkTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "qqcpa-cos-sink-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        _file = Path.Combine(_root, "a.txt");
        File.WriteAllText(_file, "hello");
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { /* 尽力而为 */ }
    }

    [Fact]
    public async Task PutFile_StoresUnderPrefixedKey()
    {
        var fake = new FakeCosStorage();
        var sink = new CosBlobSink(fake);

        await sink.PutFileAsync("ProjectFiles/1/a.txt", _file, CancellationToken.None);

        Assert.True(fake.Contains("QQCPA/ProjectFiles/1/a.txt"));
        Assert.Equal("hello", Encoding.UTF8.GetString(fake.Get("QQCPA/ProjectFiles/1/a.txt")!));
    }

    [Fact]
    public async Task ExistsEqual_UsesHeadSize()
    {
        var fake = new FakeCosStorage();
        var sink = new CosBlobSink(fake);
        await sink.PutFileAsync("ProjectFiles/1/a.txt", _file, CancellationToken.None);

        Assert.True(await sink.ExistsEqualAsync("ProjectFiles/1/a.txt", 5, CancellationToken.None));
        Assert.False(await sink.ExistsEqualAsync("ProjectFiles/1/a.txt", 6, CancellationToken.None));
    }

    [Fact]
    public async Task CreateDirectory_WritesTrailingSlashMarker()
    {
        var fake = new FakeCosStorage();
        var sink = new CosBlobSink(fake);

        await sink.CreateDirectoryAsync("ProjectFiles/1/empty", CancellationToken.None);

        Assert.True(fake.Contains("QQCPA/ProjectFiles/1/empty/"));
        Assert.Empty(fake.Get("QQCPA/ProjectFiles/1/empty/")!);
    }

    [Fact]
    public async Task Oversize_Throws()
    {
        var sink = new CosBlobSink(new FakeCosStorage(), maxObjectBytes: 3);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => sink.PutFileAsync("ProjectFiles/1/a.txt", _file, CancellationToken.None));

        Assert.Contains("5", ex.Message);
    }

    [Fact]
    public void TryClaim_IsCaseSensitive()
    {
        var sink = new CosBlobSink(new FakeCosStorage());
        Assert.True(sink.TryClaim("QQCPA/Knowledge/A/x.txt", out _));
        Assert.True(sink.TryClaim("QQCPA/Knowledge/a/x.txt", out _));
        Assert.False(sink.TryClaim("QQCPA/Knowledge/A/x.txt", out var existing));
        Assert.Equal("QQCPA/Knowledge/A/x.txt", existing);
    }

    [Fact]
    public async Task Move_IsNotSupported()
    {
        var sink = new CosBlobSink(new FakeCosStorage());

        Assert.False(sink.SupportsMove);
        await Assert.ThrowsAsync<NotSupportedException>(
            () => sink.MoveFileAsync("ProjectFiles/1/b.txt", _file, CancellationToken.None));
    }

    [Fact]
    public async Task Importer_WithCosSink_WritesExpectedKeys()
    {
        var source = Path.Combine(_root, "upload");
        var srcFile = Path.Combine(source, "Project", "Project", "Base", "1", "a.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(srcFile)!);
        File.WriteAllText(srcFile, "p");

        var fake = new FakeCosStorage();
        using var report = new StringWriter();
        var importer = new LegacyImporter(
            new CosBlobSink(fake),
            id => id == 1,
            _ => null,
            _ => null,
            report);

        await importer.RunAsync(new LegacyImportRequest(source, true, false, false, 1),
            CancellationToken.None);

        Assert.True(fake.Contains("QQCPA/ProjectFiles/1/历史文件/基本信息/a.txt"));
    }

    [Fact]
    public async Task RealCos_PutExistsDelete_RoundTrip()
    {
        var cos = CosTestConfig.CreateStorage();
        if (cos is null) return; // 无凭据：跳过

        var sink = new CosBlobSink(cos, "QQCPA/_test/legacy");
        const string key = "ImporterProbe/a.txt";
        try
        {
            await sink.PutFileAsync(key, _file, CancellationToken.None);
            Assert.True(await sink.ExistsEqualAsync(key, 5, CancellationToken.None));
        }
        finally
        {
            await cos.DeletePrefixAsync("QQCPA/_test/legacy/");
        }
    }
}
