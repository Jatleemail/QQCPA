using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using QQCPA.FileServer;
using Xunit;

namespace QQCPA.UITests;

public class LocalFileCompleteTests : IDisposable
{
    private readonly string _root;
    private readonly ChatUploadService _svc;

    public LocalFileCompleteTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "qqcpa-local-complete-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        _svc = new ChatUploadService(_root);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { /* 尽力而为 */ }
    }

    private static byte[] Bytes(string value) => Encoding.UTF8.GetBytes(value);

    private async Task<ChatUploadInitResult> UploadPartAsync(string content)
    {
        var init = _svc.Init(1, "a.bin", content.Length);
        await _svc.AppendChunkAsync(init.UploadId, 0, new MemoryStream(Bytes(content)));
        return init;
    }

    [Fact]
    public async Task LocalComplete_MovesTempToFinal()
    {
        var init = await UploadPartAsync("abcde");

        var result = _svc.Complete(init.UploadId, 1, "a.bin", 5);

        Assert.Equal("a.bin", result.Path);
        Assert.Equal("abcde", File.ReadAllText(Path.Combine(_root, "1", "a.bin")));
        Assert.False(File.Exists(_svc.GetTempPath(init.UploadId)));
    }

    [Fact]
    public async Task LocalComplete_MoveFailure_Throws()
    {
        // 让最终父路径是一个文件而不是目录：Directory.CreateDirectory 必抛 IOException。
        File.WriteAllText(Path.Combine(_root, "1"), "blocker");
        var init = await UploadPartAsync("abcde");

        Assert.Throws<IOException>(() => _svc.Complete(init.UploadId, 1, "a.bin", 5));
    }

    [Fact]
    public void LocalCreateDirectory_Failure_Throws()
    {
        Directory.CreateDirectory(Path.Combine(_root, "1"));
        File.WriteAllText(Path.Combine(_root, "1", "blocked"), "x");

        Assert.Throws<IOException>(() => _svc.CreateDirectory(1, "blocked"));
    }

    [Fact]
    public void LocalKnowledgeCreateDirectory_Failure_Throws()
    {
        Directory.CreateDirectory(Path.Combine(_root, "Knowledge"));
        File.WriteAllText(Path.Combine(_root, "Knowledge", "blocked"), "x");

        Assert.Throws<IOException>(() => _svc.CreateDirectory("Knowledge/blocked"));
    }

    [Fact]
    public async Task LocalKnowledgeComplete_Moves()
    {
        const string rel = "Knowledge/File/ServiceSystem/1/a.txt";
        var init = _svc.Init(rel, 5);
        await _svc.AppendChunkAsync(init.UploadId, 0, new MemoryStream(Bytes("abcde")));

        var result = _svc.Complete(init.UploadId, rel, 5);

        Assert.Equal(rel, result.Path);
        Assert.Equal("abcde", File.ReadAllText(
            Path.Combine(_root, "Knowledge", "File", "ServiceSystem", "1", "a.txt")));
    }
}
