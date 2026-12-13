using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using QQCPA.CosMigrator;
using QQCPA.FileServer;
using Xunit;

namespace QQCPA.UITests;

public class StoragePathsTests : IDisposable
{
    private static readonly StorageRoots Roots = new(
        Path.Combine(Path.GetTempPath(), "r-chat"),
        Path.Combine(Path.GetTempPath(), "r-proj"),
        Path.Combine(Path.GetTempPath(), "r-know"),
        Path.Combine(Path.GetTempPath(), "r-legacy"));

    private readonly string _source;

    public StoragePathsTests()
    {
        _source = Path.Combine(Path.GetTempPath(), "qqcpa-sink-src-" + Guid.NewGuid().ToString("N") + ".bin");
        File.WriteAllText(_source, "hello");
        Directory.CreateDirectory(Roots.ChatRoot);
        Directory.CreateDirectory(Roots.ProjectFilesRoot);
        Directory.CreateDirectory(Roots.KnowledgeRoot);
        Directory.CreateDirectory(Roots.LegacyRoot);
    }

    public void Dispose()
    {
        foreach (var root in new[] { Roots.ChatRoot, Roots.ProjectFilesRoot, Roots.KnowledgeRoot, Roots.LegacyRoot })
        {
            try { Directory.Delete(root, true); } catch { /* 尽力而为 */ }
        }
        try { File.Delete(_source); } catch { /* 尽力而为 */ }
    }

    [Theory]
    [InlineData("QQCPA/ProjectFiles/1/历史文件/基本信息/a.txt", "r-proj")]
    [InlineData("QQCPA/Chat/1/a.txt", "r-chat")]
    [InlineData("QQCPA/Legacy/BBS/1/a.jpg", "r-legacy")]
    [InlineData("QQCPA/Knowledge/File/ServiceSystem/1/a.doc", "r-know")]
    [InlineData("QQCPA/MyFiles/7/a.txt", "r-know")]
    [InlineData("QQCPA/Customer/Cust1/a.pdf", "r-know")]
    public void MapsKnownPrefixes(string key, string rootName)
    {
        Assert.True(StoragePaths.TryToLocalPath(key, Roots, out var path));
        Assert.StartsWith(Path.Combine(Path.GetTempPath(), rootName), path, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void UnknownPrefix_ReturnsFalse()
        => Assert.False(StoragePaths.TryToLocalPath("QQCPA/Unknown/x/a.txt", Roots, out _));

    [Fact]
    public void ParentTraversal_ReturnsFalse()
        => Assert.False(StoragePaths.TryToLocalPath("QQCPA/ProjectFiles/../evil.txt", Roots, out _));

    [Fact]
    public async Task LocalBlobSink_PutExistsMove_Works()
    {
        var sink = new LocalBlobSink(Roots);
        const string putKey = "QQCPA/ProjectFiles/1/a.txt";

        await sink.PutFileAsync(putKey, _source, CancellationToken.None);

        Assert.True(await sink.ExistsEqualAsync(putKey, 5, CancellationToken.None));
        Assert.Equal("hello", File.ReadAllText(Path.Combine(Roots.ProjectFilesRoot, "1", "a.txt")));

        const string moveKey = "QQCPA/ProjectFiles/1/b.txt";
        await sink.MoveFileAsync(moveKey, _source, CancellationToken.None);

        Assert.False(File.Exists(_source));
        Assert.Equal("hello", File.ReadAllText(Path.Combine(Roots.ProjectFilesRoot, "1", "b.txt")));
    }

    [Fact]
    public void LocalBlobSink_TryClaim_IsCaseInsensitive()
    {
        var sink = new LocalBlobSink(Roots);
        Assert.True(sink.TryClaim("QQCPA/Knowledge/A/x.txt", out _));
        Assert.False(sink.TryClaim("QQCPA/Knowledge/a/x.txt", out var existing));
        Assert.Equal("QQCPA/Knowledge/A/x.txt", existing);
    }

    [Fact]
    public async Task LocalBlobSink_CreateDirectory_Works()
    {
        var sink = new LocalBlobSink(Roots);
        await sink.CreateDirectoryAsync("QQCPA/Chat/1/empty", CancellationToken.None);
        Assert.True(Directory.Exists(Path.Combine(Roots.ChatRoot, "1", "empty")));
    }
}
