using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using QQCPA.Services;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>文件夹整体下载（断点续传）直测。前置：FileServer 在线。</summary>
[Collection("QQCPA Backend")]
public class ChatFolderDownloadTests
{
    private const int ProjectId = 52987;
    private const string ServerChatRoot = @"C:\QQCPA_ChatFiles";
    private readonly ITestOutputHelper _out;

    public ChatFolderDownloadTests(ITestOutputHelper output) => _out = output;

    private static byte[] Bytes(int seed, int count)
    {
        var b = new byte[count];
        new Random(seed).NextBytes(b);
        return b;
    }

    private static string NewTempDir() =>
        Path.Combine(Path.GetTempPath(), "qqcpa_dl_" + Guid.NewGuid().ToString("N"));

    private static string ServerFolder(string name) =>
        Path.Combine(ServerChatRoot, ProjectId.ToString(), name);

    [Fact(DisplayName = "TC-CHATDL-01 全量下载还原目录结构，内容逐字节相等")]
    public async Task RunAsync_DownloadsWholeTree()
    {
        var src = ServerFolder("FsDl1");
        Directory.CreateDirectory(src);
        var a = Bytes(5, 3000);
        var b = Bytes(6, 12345);
        var c = Bytes(7, 17);
        // 下载与清单均以 COS 为准：经上传端点造数据（双写 COS+本地）
        await ServerProbeFiles.UploadAsync("chat", ProjectId, "FsDl1/a.bin", a);
        await ServerProbeFiles.UploadAsync("chat", ProjectId, "FsDl1/deep/b.bin", b);
        await ServerProbeFiles.UploadAsync("chat", ProjectId, "FsDl1/deep/deeper/c.bin", c);

        var target = NewTempDir();
        try
        {
            var dl = new ChatFolderDownloader(new ChatFileService());
            var res = await dl.RunAsync(ProjectId, "FsDl1", target);

            Assert.Equal(3, res.TotalFiles);
            Assert.Equal(3, res.Downloaded);
            Assert.Equal(0, res.Skipped);
            Assert.Empty(res.FailedPaths);

            // 前缀被剥掉，目录结构在 target 下原样还原
            Assert.Equal(a, File.ReadAllBytes(Path.Combine(target, "a.bin")));
            Assert.Equal(b, File.ReadAllBytes(Path.Combine(target, "deep", "b.bin")));
            Assert.Equal(c, File.ReadAllBytes(Path.Combine(target, "deep", "deeper", "c.bin")));
            _out.WriteLine($"Downloaded={res.Downloaded} Bytes={res.TotalBytes}");
        }
        finally
        {
            try { Directory.Delete(src, true); } catch { }
            ServerProbeFiles.CleanupCos("chat", ProjectId, "FsDl1");
            try { Directory.Delete(target, true); } catch { }
        }
    }

    [Fact(DisplayName = "TC-CHATDL-02 二次下载跳过已完成文件（不重下、不改 mtime）")]
    public async Task RunAsync_SkipsAlreadyCompleteFiles()
    {
        var src = ServerFolder("FsDl2");
        Directory.CreateDirectory(src);
        // 下载与清单均以 COS 为准：经上传端点造数据
        await ServerProbeFiles.UploadAsync("chat", ProjectId, "FsDl2/x.bin", Bytes(8, 2000));

        var target = NewTempDir();
        try
        {
            var dl = new ChatFolderDownloader(new ChatFileService());
            await dl.RunAsync(ProjectId, "FsDl2", target);

            var local = Path.Combine(target, "x.bin");
            var stamp = File.GetLastWriteTimeUtc(local);
            File.SetLastWriteTimeUtc(local, stamp.AddMinutes(-30)); // 埋一个可观测的时间戳

            var res = await dl.RunAsync(ProjectId, "FsDl2", target);

            Assert.Equal(1, res.TotalFiles);
            Assert.Equal(0, res.Downloaded);
            Assert.Equal(1, res.Skipped);
            // 未被重写才会保留我们埋下的旧时间戳
            Assert.Equal(stamp.AddMinutes(-30), File.GetLastWriteTimeUtc(local));
        }
        finally
        {
            try { Directory.Delete(src, true); } catch { }
            ServerProbeFiles.CleanupCos("chat", ProjectId, "FsDl2");
            try { Directory.Delete(target, true); } catch { }
        }
    }

    /// <summary>同步回调的 IProgress 实现。Progress&lt;T&gt; 会 Post 到线程池，测试里会变成竞态。</summary>
    private sealed class SyncProgress<T> : IProgress<T>
    {
        private readonly Action<T> _on;
        public SyncProgress(Action<T> on) => _on = on;
        public void Report(T value) => _on(value);
    }

    [Fact(DisplayName = "TC-CHATDL-04 单个文件无法就位时其余文件照常下载（fail-forward）")]
    public async Task RunAsync_ContinuesAfterOneFileFails()
    {
        var src = ServerFolder("FsDl4");
        Directory.CreateDirectory(src);
        var good = Bytes(10, 100);
        // 下载与清单均以 COS 为准：经上传端点造数据
        await ServerProbeFiles.UploadAsync("chat", ProjectId, "FsDl4/bad.bin", Bytes(11, 100));
        await ServerProbeFiles.UploadAsync("chat", ProjectId, "FsDl4/good.bin", good);

        var target = NewTempDir();
        try
        {
            // 在 bad.bin 的目标位置放一个同名目录，使其无法就位；
            // 清单按 OrdinalIgnoreCase 排序，bad.bin 排在 good.bin 之前，故它是第一个
            Directory.CreateDirectory(Path.Combine(target, "bad.bin"));

            var dl = new ChatFolderDownloader(new ChatFileService());
            var res = await dl.RunAsync(ProjectId, "FsDl4", target);

            Assert.Equal(2, res.TotalFiles);
            Assert.Equal(1, res.Downloaded);
            Assert.Contains("FsDl4/bad.bin", res.FailedPaths);
            Assert.Equal(good, File.ReadAllBytes(Path.Combine(target, "good.bin")));
        }
        finally
        {
            try { Directory.Delete(src, true); } catch { }
            ServerProbeFiles.CleanupCos("chat", ProjectId, "FsDl4");
            try { Directory.Delete(target, true); } catch { }
        }
    }

    [Fact(DisplayName = "TC-CHATDL-05 中途取消会中断，且已完成文件保留在盘上")]
    public async Task RunAsync_CancelMidway_KeepsCompletedFiles()
    {
        var src = ServerFolder("FsDl5");
        Directory.CreateDirectory(src);
        var a = Bytes(12, 200);
        // 下载与清单均以 COS 为准：经上传端点造数据
        await ServerProbeFiles.UploadAsync("chat", ProjectId, "FsDl5/a.bin", a);
        await ServerProbeFiles.UploadAsync("chat", ProjectId, "FsDl5/b.bin", Bytes(13, 200));
        await ServerProbeFiles.UploadAsync("chat", ProjectId, "FsDl5/c.bin", Bytes(14, 200));

        var target = NewTempDir();
        try
        {
            using var cts = new CancellationTokenSource();
            // 第一个文件落盘后立刻取消，使第二次循环撞上 ThrowIfCancellationRequested
            var progress = new SyncProgress<FolderDownloadProgress>(p =>
            {
                if (p.DoneFiles == 1) cts.Cancel();
            });

            var dl = new ChatFolderDownloader(new ChatFileService());
            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => dl.RunAsync(ProjectId, "FsDl5", target, progress, cts.Token));

            // 已完成的 a.bin 必须留在盘上——取消不清空已下的成果，否则续传无从谈起
            Assert.Equal(a, File.ReadAllBytes(Path.Combine(target, "a.bin")));
            Assert.False(File.Exists(Path.Combine(target, "c.bin")));
        }
        finally
        {
            try { Directory.Delete(src, true); } catch { }
            ServerProbeFiles.CleanupCos("chat", ProjectId, "FsDl5");
            try { Directory.Delete(target, true); } catch { }
        }
    }

    /// <summary>转发到真实服务器的记录型 handler：记下每个请求的 Range 头与响应体实际字节数。
    /// 用来把「断点续传」证成可观测事实——最终文件正确并不能区分「续传」与「从 0 重下」。</summary>
    private sealed class RecordingHandler : DelegatingHandler
    {
        public List<(string Uri, string Range, long Bytes)> Calls { get; } = new();

        public RecordingHandler(HttpMessageHandler inner) : base(inner) { }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var resp = await base.SendAsync(request, ct);
            var body = await resp.Content.ReadAsByteArrayAsync(ct);
            Calls.Add((request.RequestUri?.PathAndQuery ?? "", request.Headers.Range?.ToString() ?? "", body.Length));
            resp.Content = new ByteArrayContent(body); // 体已被读走，重新包回去给上层
            return resp;
        }
    }

    [Fact(DisplayName = "TC-CHATDL-07 真 HTTP 端到端：断点续传只拉剩余字节，不是从 0 重下")]
    public async Task RunAsync_RealServer_ResumesByFetchingOnlyRemainder()
    {
        var src = ServerFolder("FsDl7");
        Directory.CreateDirectory(src);
        var payload = Bytes(15, 8000);
        // 下载与清单均以 COS 为准：经上传端点造数据
        await ServerProbeFiles.UploadAsync("chat", ProjectId, "FsDl7/z.bin", payload);

        var target = NewTempDir();
        try
        {
            Directory.CreateDirectory(target);
            File.WriteAllBytes(Path.Combine(target, "z.bin" + ChatFolderDownloader.PartSuffix),
                payload.Take(3000).ToArray());

            var spy = new RecordingHandler(new HttpClientHandler());
            var dl = new ChatFolderDownloader(new ChatFileService("http://localhost:5000", spy));

            var res = await dl.RunAsync(ProjectId, "FsDl7", target);

            Assert.Equal(1, res.Downloaded);
            Assert.Equal(payload, File.ReadAllBytes(Path.Combine(target, "z.bin")));

            var fileCall = spy.Calls.Single(c => c.Uri.Contains("/api/chat/files/"));
            _out.WriteLine($"Range={fileCall.Range} bytes={fileCall.Bytes}");

            Assert.Equal("bytes=3000-", fileCall.Range);
            // 关键断言：线上只传了剩余 5000 字节。若退化成从 0 重下会是 8000。
            Assert.Equal(payload.Length - 3000, fileCall.Bytes);
        }
        finally
        {
            try { Directory.Delete(src, true); } catch { }
            ServerProbeFiles.CleanupCos("chat", ProjectId, "FsDl7");
            try { Directory.Delete(target, true); } catch { }
        }
    }

    [Fact(DisplayName = "TC-CHATDL-08 同一目标目录并发下载被拒，结束后可再次下载")]
    public async Task RunAsync_RejectsConcurrentRunOnSameTarget()
    {
        var src = ServerFolder("FsDl8");
        Directory.CreateDirectory(src);
        // 下载与清单均以 COS 为准：经上传端点造数据
        await ServerProbeFiles.UploadAsync("chat", ProjectId, "FsDl8/a.bin", Bytes(16, 500));
        await ServerProbeFiles.UploadAsync("chat", ProjectId, "FsDl8/b.bin", Bytes(17, 500));

        var target = NewTempDir();
        try
        {
            var dl = new ChatFolderDownloader(new ChatFileService());

            // 面板每次导航都会重建，同一目录可能被两个面板先后点到；
            // 两个 run 同时写同一个 .part 会写出坏文件，故由下载器守住这个不变式。
            Exception? second = null;
            var progress = new SyncProgress<FolderDownloadProgress>(p =>
            {
                if (second is null && p.DoneFiles == 1)
                {
                    try { dl.RunAsync(ProjectId, "FsDl8", target).GetAwaiter().GetResult(); }
                    catch (Exception ex) { second = ex; }
                }
            });

            await dl.RunAsync(ProjectId, "FsDl8", target, progress);

            Assert.IsType<InvalidOperationException>(second);

            // 上一轮结束后必须放行，否则第二次点「下载」永远被拒
            var again = await dl.RunAsync(ProjectId, "FsDl8", target);
            Assert.Empty(again.FailedPaths);
        }
        finally
        {
            try { Directory.Delete(src, true); } catch { }
            ServerProbeFiles.CleanupCos("chat", ProjectId, "FsDl8");
            try { Directory.Delete(target, true); } catch { }
        }
    }

    [Fact(DisplayName = "TC-CHATDL-09 取消后再跑一次即续传：已完成的不重下")]
    public async Task RunAsync_RerunAfterCancel_ResumesInsteadOfRedownloading()
    {
        var src = ServerFolder("FsDl9");
        Directory.CreateDirectory(src);
        var a = Bytes(18, 400);
        // 下载与清单均以 COS 为准：经上传端点造数据
        await ServerProbeFiles.UploadAsync("chat", ProjectId, "FsDl9/a.bin", a);
        await ServerProbeFiles.UploadAsync("chat", ProjectId, "FsDl9/b.bin", Bytes(19, 400));
        await ServerProbeFiles.UploadAsync("chat", ProjectId, "FsDl9/c.bin", Bytes(20, 400));

        var target = NewTempDir();
        try
        {
            using var cts = new CancellationTokenSource();
            var progress = new SyncProgress<FolderDownloadProgress>(p =>
            {
                if (p.DoneFiles == 1) cts.Cancel();
            });

            var dl = new ChatFolderDownloader(new ChatFileService());
            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => dl.RunAsync(ProjectId, "FsDl9", target, progress, cts.Token));

            // 用户就这么再点一次「下载」、选同一个目录——这正是设计承诺的续传路径
            var res = await dl.RunAsync(ProjectId, "FsDl9", target);

            Assert.Empty(res.FailedPaths);
            Assert.Equal(1, res.Skipped);      // a.bin 已完成，不重下
            Assert.Equal(2, res.Downloaded);   // b.bin/c.bin 补齐
            Assert.Equal(3, res.TotalFiles);
            Assert.Equal(a, File.ReadAllBytes(Path.Combine(target, "a.bin")));
            Assert.False(Directory.EnumerateFiles(target, "*.part", SearchOption.AllDirectories).Any(),
                "收尾后不应残留 .part");
        }
        finally
        {
            try { Directory.Delete(src, true); } catch { }
            ServerProbeFiles.CleanupCos("chat", ProjectId, "FsDl9");
            try { Directory.Delete(target, true); } catch { }
        }
    }

    [Fact(Skip = "点「下载」会弹原生目录对话框，本机无法注入合成输入；需交互式桌面会话执行。",
          DisplayName = "TC-CHATDL-UI1 文件夹气泡「下载」→ 选目录 → 进度区出现 → 传完弹汇总")]
    public void UI1_FolderBubble_DownloadWholeFolder() { }

    [Theory(DisplayName = "TC-CHATDL-06 相对路径解析：接受前缀内合法路径，拒绝一切越界/非法写法")]
    // 合法
    [InlineData("Photos", "Photos/a/b.png", true)]
    [InlineData("Photos", @"Photos\a\b.png", true)]
    [InlineData("", "a/b.png", true)]
    // 越界与非法
    [InlineData("Photos", "Photos/../evil.txt", false)]
    [InlineData("Photos", "Photos/sub/../../evil.txt", false)]
    [InlineData("Photos", "Other/a.png", false)]
    [InlineData("Photos", "Photos/C:/Windows/x.dll", false)]
    [InlineData("Photos", "C:/Windows/x.dll", false)]
    [InlineData("Photos", "Photos/", false)]
    [InlineData("Photos", "", false)]
    public void ResolveLocalPath_AcceptsInside_RejectsEscapes(string prefix, string rel, bool expectedOk)
    {
        var target = NewTempDir();
        Directory.CreateDirectory(target);
        try
        {
            var got = ChatFolderDownloader.ResolveLocalPath(target, prefix, rel);

            if (expectedOk)
            {
                Assert.NotNull(got);
                Assert.StartsWith(Path.GetFullPath(target), got!);
            }
            else
            {
                Assert.Null(got);
            }
        }
        finally
        {
            try { Directory.Delete(target, true); } catch { }
        }
    }

    [Fact(DisplayName = "TC-CHATDL-03 半截 .part 续传补齐，最终文件正确且 .part 不残留")]
    public async Task RunAsync_ResumesHalfWrittenPartFile()
    {
        var src = ServerFolder("FsDl3");
        Directory.CreateDirectory(src);
        var payload = Bytes(9, 8000);
        // 下载与清单均以 COS 为准：经上传端点造数据
        await ServerProbeFiles.UploadAsync("chat", ProjectId, "FsDl3/y.bin", payload);

        var target = NewTempDir();
        try
        {
            // 预置半截 .part：前 3000 字节是正确内容，模拟上次中断
            Directory.CreateDirectory(target);
            File.WriteAllBytes(Path.Combine(target, "y.bin" + ChatFolderDownloader.PartSuffix),
                payload.Take(3000).ToArray());

            var dl = new ChatFolderDownloader(new ChatFileService());
            var res = await dl.RunAsync(ProjectId, "FsDl3", target);

            Assert.Equal(1, res.Downloaded);
            Assert.Empty(res.FailedPaths);
            Assert.Equal(payload, File.ReadAllBytes(Path.Combine(target, "y.bin")));
            Assert.False(File.Exists(Path.Combine(target, "y.bin" + ChatFolderDownloader.PartSuffix)));
        }
        finally
        {
            try { Directory.Delete(src, true); } catch { }
            ServerProbeFiles.CleanupCos("chat", ProjectId, "FsDl3");
            try { Directory.Delete(target, true); } catch { }
        }
    }
}
