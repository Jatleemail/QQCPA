using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using QQCPA.CosMigrator;
using QQCPA.FileServer;
using Xunit;

namespace QQCPA.UITests;

public class SyncRunnerTests : IDisposable
{
    private readonly string _root;
    private readonly StorageRoots _roots;
    private readonly FakeCosStorage _fake;
    private readonly SyncRunner _runner;

    public SyncRunnerTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "qqcpa-sync-" + Guid.NewGuid().ToString("N"));
        _roots = new StorageRoots(
            Path.Combine(_root, "chat"),
            Path.Combine(_root, "proj"),
            Path.Combine(_root, "know"),
            Path.Combine(_root, "legacy"));
        Directory.CreateDirectory(_roots.ChatRoot);
        Directory.CreateDirectory(_roots.ProjectFilesRoot);
        Directory.CreateDirectory(_roots.KnowledgeRoot);
        Directory.CreateDirectory(_roots.LegacyRoot);

        _fake = new FakeCosStorage();
        _runner = new SyncRunner(_roots, new LocalBlobSink(_roots), new CosBlobSink(_fake), _fake);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { /* 尽力而为 */ }
    }

    private static void Write(string root, string relativePath, string content)
    {
        var full = Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
    }

    private async Task<(SyncSummary Summary, string Report)> RunLocalToCosAsync(bool includeEmptyDirs = false)
    {
        using var report = new StringWriter(CultureInfo.InvariantCulture);
        var summary = await _runner.RunLocalToCosAsync(includeEmptyDirs, report, CancellationToken.None);
        return (summary, report.ToString());
    }

    private async Task<(SyncSummary Summary, string Report)> RunCosToLocalAsync()
    {
        using var report = new StringWriter(CultureInfo.InvariantCulture);
        var summary = await _runner.RunCosToLocalAsync(report, CancellationToken.None);
        return (summary, report.ToString());
    }

    [Fact]
    public async Task LocalToCos_MapsAllFourRoots()
    {
        Write(_roots.ProjectFilesRoot, "1/a.txt", "p");
        Write(_roots.ChatRoot, "1/b.txt", "c");
        Write(_roots.KnowledgeRoot, "Knowledge/File/ServiceSystem/1/c.doc", "k");
        Write(_roots.LegacyRoot, "BBS/1/d.jpg", "l");

        await RunLocalToCosAsync();

        Assert.True(_fake.Contains("QQCPA/ProjectFiles/1/a.txt"));
        Assert.True(_fake.Contains("QQCPA/Chat/1/b.txt"));
        Assert.True(_fake.Contains("QQCPA/Knowledge/File/ServiceSystem/1/c.doc"));
        Assert.True(_fake.Contains("QQCPA/Legacy/BBS/1/d.jpg"));
    }

    [Fact]
    public async Task LocalToCos_ExcludesTemp()
    {
        Write(_roots.ProjectFilesRoot, "_temp/x.part", "x");
        Write(_roots.KnowledgeRoot, "_temp/y.part", "y");

        await RunLocalToCosAsync();

        Assert.False(_fake.Contains("QQCPA/ProjectFiles/_temp/x.part"));
        Assert.False(_fake.Contains("QQCPA/_temp/y.part"));
    }

    [Fact]
    public async Task LocalToCos_EmptyDir_WritesMarker()
    {
        Directory.CreateDirectory(Path.Combine(_roots.ProjectFilesRoot, "1", "empty"));

        await RunLocalToCosAsync(includeEmptyDirs: true);

        Assert.True(_fake.Contains("QQCPA/ProjectFiles/1/empty/"));
    }

    [Fact]
    public async Task LocalToCos_SameSize_Skips()
    {
        Write(_roots.ProjectFilesRoot, "1/a.txt", "same");
        await _fake.PutObjectAsync("QQCPA/ProjectFiles/1/a.txt",
            new MemoryStream(Encoding.UTF8.GetBytes("same")));

        var (summary, report) = await RunLocalToCosAsync();

        Assert.True(summary.Skipped >= 1);
        Assert.Contains("skipped", report);
    }

    [Fact]
    public async Task CosToLocal_WritesFilesAndMarkers()
    {
        await _fake.PutObjectAsync("QQCPA/Knowledge/File/ServiceSystem/1/c.doc",
            new MemoryStream(Encoding.UTF8.GetBytes("k")));
        await _fake.PutObjectAsync("QQCPA/ProjectFiles/1/empty/", new MemoryStream());

        await RunCosToLocalAsync();

        Assert.True(File.Exists(Path.Combine(
            _roots.KnowledgeRoot, "Knowledge", "File", "ServiceSystem", "1", "c.doc")));
        Assert.True(Directory.Exists(Path.Combine(_roots.ProjectFilesRoot, "1", "empty")));
    }

    [Fact]
    public async Task CosToLocal_CaseCollision_ReportsAndDoesNotOverwrite()
    {
        await _fake.PutObjectAsync("QQCPA/Knowledge/A/x.txt",
            new MemoryStream(Encoding.UTF8.GetBytes("upper")));
        await _fake.PutObjectAsync("QQCPA/Knowledge/a/x.txt",
            new MemoryStream(Encoding.UTF8.GetBytes("lower")));

        var (summary, report) = await RunCosToLocalAsync();

        Assert.Equal(1, summary.Failed);
        Assert.Contains("collision", report);
        var target = Path.Combine(_roots.KnowledgeRoot, "Knowledge", "A", "x.txt");
        Assert.Equal("upper", File.ReadAllText(target));
    }

    [Fact]
    public async Task CosToLocal_ExcludesTemp()
    {
        await _fake.PutObjectAsync("QQCPA/_temp/x.part",
            new MemoryStream(Encoding.UTF8.GetBytes("x")));

        await RunCosToLocalAsync();

        Assert.False(File.Exists(Path.Combine(_roots.KnowledgeRoot, "_temp", "x.part")));
    }
}
