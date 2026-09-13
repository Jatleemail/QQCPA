using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using QQCPA.Services;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>续传客户端两个方法的直测。前置：FileServer 在线。</summary>
[Collection("QQCPA Backend")]
public class ChatFileServiceTests
{
    private const int ProjectId = 52987;
    private const string ServerChatRoot = @"C:\QQCPA_ChatFiles";
    private readonly ITestOutputHelper _out;

    public ChatFileServiceTests(ITestOutputHelper output) => _out = output;

    [Fact(DisplayName = "TC-CHATFS-01 GetExistingAsync 命中已存在文件并隔离非法路径")]
    public async Task GetExistingAsync_ReturnsExistingAndInvalid()
    {
        var dir = Path.Combine(ServerChatRoot, ProjectId.ToString(), "FsProbe");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "x.txt"), "x");

        try
        {
            var svc = new ChatFileService();
            var res = await svc.GetExistingAsync(ProjectId,
                new[] { "FsProbe/x.txt", "FsProbe/nothere.txt", "FsProbe/../../evil.txt" });

            Assert.Contains("FsProbe/x.txt", res.Existing);
            Assert.DoesNotContain("FsProbe/nothere.txt", res.Existing);
            Assert.Contains("FsProbe/../../evil.txt", res.Invalid);
            _out.WriteLine($"Existing={res.Existing.Count} Invalid={res.Invalid.Count}");
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    [Fact(DisplayName = "TC-CHATFS-02 ListFolderFilesAsync 返回相对路径与大小，缺失前缀返回空")]
    public async Task ListFolderFilesAsync_ReturnsFiles_EmptyWhenMissing()
    {
        var dir = Path.Combine(ServerChatRoot, ProjectId.ToString(), "FsProbe2", "deep");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "y.txt"), "yy");

        try
        {
            var svc = new ChatFileService();
            var res = await svc.ListFolderFilesAsync(ProjectId, "FsProbe2");
            Assert.Single(res.Files);
            Assert.Equal("FsProbe2/deep/y.txt", res.Files[0].Path);
            Assert.Equal(2, res.Files[0].Size);
            Assert.False(res.Truncated);

            var missing = await svc.ListFolderFilesAsync(ProjectId, "FsProbe2Missing");
            Assert.Empty(missing.Files);
            Assert.False(missing.Truncated);
        }
        finally
        {
            try { Directory.Delete(Path.Combine(ServerChatRoot, ProjectId.ToString(), "FsProbe2"), true); } catch { }
        }
    }

    [Fact(DisplayName = "TC-CHATFS-03 可指向自定义服务器地址（离线停靠场景的测试缝）")]
    public async Task Constructor_AcceptsExplicitServerUrl()
    {
        var dead = new ChatFileService("http://localhost:59999");
        await Assert.ThrowsAnyAsync<Exception>(
            () => dead.GetExistingAsync(ProjectId, new[] { "a/b.txt" }));
    }
}
