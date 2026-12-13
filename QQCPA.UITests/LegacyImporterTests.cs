using System;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using QQCPA.CosMigrator;
using QQCPA.FileServer;
using Xunit;

namespace QQCPA.UITests;

public class LegacyImporterTests : IDisposable
{
    private readonly string _root;
    private readonly string _source;
    private readonly StorageRoots _roots;

    public LegacyImporterTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "qqcpa-legacy-import-" + Guid.NewGuid().ToString("N"));
        _source = Path.Combine(_root, "upload");
        _roots = new StorageRoots(
            Path.Combine(_root, "chat"),
            Path.Combine(_root, "proj"),
            Path.Combine(_root, "know"),
            Path.Combine(_root, "legacy"));
        Directory.CreateDirectory(_source);
        Directory.CreateDirectory(_roots.ChatRoot);
        Directory.CreateDirectory(_roots.ProjectFilesRoot);
        Directory.CreateDirectory(_roots.KnowledgeRoot);
        Directory.CreateDirectory(_roots.LegacyRoot);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { /* 尽力而为 */ }
    }

    private string WriteSource(string relativePath, string content)
    {
        var full = Path.Combine(_source, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
        return full;
    }

    private async Task<(LegacyImportSummary Summary, string Report)> RunAsync(
        bool includeRoot = true, bool dryRun = false, bool move = false)
    {
        using var writer = new StringWriter(CultureInfo.InvariantCulture);
        var importer = new LegacyImporter(
            new LocalBlobSink(_roots),
            id => id == 1,
            id => id == 10 ? 1 : null,
            id => id == 20 ? 10 : null,
            writer);
        var summary = await importer.RunAsync(
            new LegacyImportRequest(_source, includeRoot, dryRun, move, 1),
            CancellationToken.None);
        return (summary, writer.ToString());
    }

    [Fact]
    public async Task ProjectBranch_MapsToHistoryFolder()
    {
        WriteSource("Project/Project/Base/1/a.txt", "p");

        var (_, report) = await RunAsync();

        Assert.True(File.Exists(Path.Combine(
            _roots.ProjectFilesRoot, "1", "历史文件", "基本信息", "a.txt")));
        Assert.Contains("copied", report);
    }

    [Fact]
    public async Task Knowledge_MapsToKnowledgeRoot()
    {
        WriteSource("Knowledge/File/ServiceSystem/1/b.doc", "k");

        await RunAsync();

        Assert.True(File.Exists(Path.Combine(
            _roots.KnowledgeRoot, "Knowledge", "File", "ServiceSystem", "1", "b.doc")));
    }

    [Fact]
    public async Task OtherBranches_GoToLegacy()
    {
        WriteSource("Customer/Cust1/c.pdf", "c");

        await RunAsync();

        Assert.True(File.Exists(Path.Combine(
            _roots.LegacyRoot, "Customer", "Cust1", "c.pdf")));
    }

    [Fact]
    public async Task RootFile_GoesToLegacyRoot()
    {
        WriteSource("loose.txt", "r");

        var (_, report) = await RunAsync(includeRoot: true);

        Assert.True(File.Exists(Path.Combine(_roots.LegacyRoot, "_root", "loose.txt")));
        Assert.Contains("copied", report);
    }

    [Fact]
    public async Task Orphan_GoesToOrphanFolder()
    {
        WriteSource("Project/Project/Base/999/x.txt", "o");

        var (_, report) = await RunAsync();

        Assert.True(File.Exists(Path.Combine(
            _roots.ProjectFilesRoot, "_orphan", "Base", "999", "x.txt")));
        Assert.Contains("copied", report);
    }

    [Fact]
    public async Task DuplicateTarget_ReportsCollision()
    {
        WriteSource("Project/Project/Base/1/a.txt", "one");
        WriteSource("Project/Project/Base/0001/a.txt", "two");

        var (summary, report) = await RunAsync();

        Assert.Equal(1, summary.Copied);
        Assert.Equal(1, summary.Failed);
        Assert.Contains("collision", report);
        var target = Path.Combine(_roots.ProjectFilesRoot, "1", "历史文件", "基本信息", "a.txt");
        Assert.True(File.Exists(target));
        Assert.Contains(File.ReadAllText(target), new[] { "one", "two" });
    }

    [Fact]
    public async Task SameSizeTarget_IsSkipped()
    {
        WriteSource("Project/Project/Base/1/a.txt", "same");
        await RunAsync();

        var (summary, report) = await RunAsync();

        Assert.True(summary.Skipped >= 1);
        Assert.Contains("skipped", report);
    }

    [Fact]
    public async Task Move_RemovesSource()
    {
        var source = WriteSource("Project/Project/Base/1/a.txt", "move");

        await RunAsync(move: true);

        Assert.False(File.Exists(source));
        Assert.True(File.Exists(Path.Combine(
            _roots.ProjectFilesRoot, "1", "历史文件", "基本信息", "a.txt")));
    }

    [Fact]
    public async Task DryRun_WritesNothing_AndReportsTargetStatus()
    {
        WriteSource("Project/Project/Base/1/a.txt", "p");
        WriteSource("Customer/Cust1/c.pdf", "c");

        var (_, report) = await RunAsync(dryRun: true);

        Assert.Empty(Directory.EnumerateFiles(_roots.ProjectFilesRoot, "*", SearchOption.AllDirectories));
        Assert.Empty(Directory.EnumerateFiles(_roots.LegacyRoot, "*", SearchOption.AllDirectories));
        Assert.Contains("copied-target", report);
        Assert.Contains("legacy-target", report);
    }

    [Fact]
    public async Task Report_HasExpectedStatuses()
    {
        WriteSource("Project/Project/Base/1/a.txt", "p");
        WriteSource("Project/Project/Base/999/x.txt", "o");
        WriteSource("Customer/Cust1/c.pdf", "c");
        WriteSource("loose.txt", "r");

        var (_, report) = await RunAsync(includeRoot: false, dryRun: true);

        Assert.Contains("copied-target", report);
        Assert.Contains("orphan-target", report);
        Assert.Contains("legacy-target", report);
        Assert.Contains("report-only", report);
    }
}
