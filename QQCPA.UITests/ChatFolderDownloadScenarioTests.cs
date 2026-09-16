using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using QQCPA.Services;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 文件夹气泡「下载」按钮的手动场景复刻（2026-09-16 用户手动测试失败后的定位用例）。
///
/// 手动场景：项目 52987 群聊里唯一一条文件夹消息「AnimeProductionStudio」
/// （2026-09-15 上传，694 个文件 / 25 MB，含 7 个 0 字节文件、obj/ 构建产物、
/// 带逗号的文件名 .NETCoreApp,Version=*.AssemblyAttributes.cs）。点击文件夹气泡
/// 「下载」→ 选目录 → <see cref="ChatFolderDownloader.RunAsync"/>(52987, "AnimeProductionStudio", 目标)。
/// OpenFolderDialog 是原生对话框、本机无法注入合成输入（同 TC-CHATDL-UI1 的限制），
/// 故从 RunAsync 起测——按钮处理器里 RunAsync 之前只有对话框与 UI 状态位。
///
/// 用例意图：
/// - TC-FSDL-01 服务端在线：整包下载必须全数成功（失败即真实产品缺陷）；
/// - TC-FSDL-02 服务端离线：抛 HttpRequestException——用户所见「下载失败: …」弹窗的
///   最可能来源，证明离线走的是可预期错误路径而非崩溃；
/// - TC-FSDL-03 二次下载全部跳过：「已完成由目标目录派生」的续传承诺在真实数据上成立。
/// 前置：FileServer 在线（01/03）；02 无前置。服务端真实数据只读，不删不写。
/// </summary>
[Collection("QQCPA Backend")]
public class ChatFolderDownloadScenarioTests
{
    private const int ProjectId = 52987;
    private const string RealPrefix = "AnimeProductionStudio";

    /// <summary>服务端真实数据根目录（昨日实际上传），只读。</summary>
    private static string ServerRoot => $@"C:\QQCPA_ChatFiles\{ProjectId}\{RealPrefix}";

    private readonly ITestOutputHelper _out;

    public ChatFolderDownloadScenarioTests(ITestOutputHelper output) => _out = output;

    private static string NewTempDir() =>
        Path.Combine(Path.GetTempPath(), "qqcpa_fsdl_" + Guid.NewGuid().ToString("N"));

    /// <summary>服务端相对路径（以 \ 分隔）清单，作为「应下载到什么」的唯一事实源。</summary>
    private static List<string> ServerRelativeFiles() =>
        Directory.EnumerateFiles(ServerRoot, "*", SearchOption.AllDirectories)
            .Select(p => Path.GetRelativePath(ServerRoot, p))
            .ToList();

    [Fact(DisplayName = "TC-FSDL-01 服务端在线：694 文件真实文件夹整包下载，全数成功、抽样逐字节相等、无 .part 残留")]
    public async Task ServerOnline_RealFolder_DownloadsEveryFile()
    {
        var expected = ServerRelativeFiles();
        Assert.True(expected.Count >= 694,
            $"服务端真实数据异常：只剩 {expected.Count} 个文件（应为 694）");

        var target = NewTempDir();
        try
        {
            var dl = new ChatFolderDownloader(new ChatFileService());
            var res = await dl.RunAsync(ProjectId, RealPrefix, target);

            _out.WriteLine($"Total={res.TotalFiles} Downloaded={res.Downloaded} Skipped={res.Skipped} " +
                           $"Failed={res.FailedPaths.Count} Bytes={res.TotalBytes}");
            Assert.Empty(res.FailedPaths);
            Assert.Equal(expected.Count, res.TotalFiles);
            Assert.Equal(expected.Count, res.Downloaded);
            Assert.Equal(0, res.Skipped);

            // 本地树与服务端一一对应（大小写不敏感比较，与服务端/客户端口径一致）
            var local = Directory.EnumerateFiles(target, "*", SearchOption.AllDirectories)
                .Select(p => Path.GetRelativePath(target, p))
                .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                .ToList();
            Assert.Equal(expected.OrderBy(p => p, StringComparer.OrdinalIgnoreCase), local);

            // 逐字节抽样：全部 0 字节文件、带逗号文件名、最长相对路径、随机 10 个
            var sample = new List<string>(expected.Where(p =>
                new FileInfo(Path.Combine(ServerRoot, p)).Length == 0));
            sample.Add(expected.First(p => p.Contains(',')));        // .NETCoreApp,Version=…cs
            sample.Add(expected.OrderByDescending(p => p.Length).First());
            var rnd = new Random(42);
            sample.AddRange(expected.OrderBy(_ => rnd.Next()).Take(10));
            foreach (var rel in sample)
            {
                var server = File.ReadAllBytes(Path.Combine(ServerRoot, rel));
                var got = File.ReadAllBytes(Path.Combine(target, rel));
                Assert.True(server.SequenceEqual(got), $"内容不一致: {rel}");
            }
            _out.WriteLine($"抽样比对 {sample.Count} 个文件全部逐字节相等");

            // 收尾后不应残留 .part
            Assert.False(Directory.EnumerateFiles(target,
                "*" + ChatFolderDownloader.PartSuffix, SearchOption.AllDirectories).Any(),
                "收尾后不应残留 .part");
        }
        finally
        {
            try { Directory.Delete(target, true); } catch { }
        }
    }

    [Fact(DisplayName = "TC-FSDL-02 服务端离线：抛 HttpRequestException（手动所见「下载失败: …」弹窗的来源），不崩溃")]
    public async Task ServerOffline_ThrowsHttpRequestException()
    {
        // 指向一个无人监听的端口，等价于「FileServer 没启动」
        var dl = new ChatFolderDownloader(new ChatFileService("http://localhost:59999"));
        var target = NewTempDir();
        try
        {
            var ex = await Assert.ThrowsAsync<HttpRequestException>(
                () => dl.RunAsync(ProjectId, RealPrefix, target));
            _out.WriteLine($"离线异常类型={ex.GetType().Name} 消息={ex.Message}");
            // 按钮处理器 catch (Exception) 会把它弹成「下载失败: …」——可预期错误路径，而非进程崩溃
        }
        finally
        {
            try { Directory.Delete(target, true); } catch { }
        }
    }

    [Fact(DisplayName = "TC-FSDL-03 二次下载全部跳过：已完成由目标目录派生，不重下任何文件")]
    public async Task SecondRun_SkipsEverything()
    {
        var expected = ServerRelativeFiles();
        Assert.True(expected.Count >= 694,
            $"服务端真实数据异常：只剩 {expected.Count} 个文件（应为 694）");

        var target = NewTempDir();
        try
        {
            var dl = new ChatFolderDownloader(new ChatFileService());
            var first = await dl.RunAsync(ProjectId, RealPrefix, target);
            Assert.Empty(first.FailedPaths);

            var second = await dl.RunAsync(ProjectId, RealPrefix, target);
            _out.WriteLine($"首次: Downloaded={first.Downloaded}；二次: Skipped={second.Skipped} Downloaded={second.Downloaded}");
            Assert.Empty(second.FailedPaths);
            Assert.Equal(expected.Count, second.TotalFiles);
            Assert.Equal(expected.Count, second.Skipped);   // 一个都不重下
            Assert.Equal(0, second.Downloaded);
        }
        finally
        {
            try { Directory.Delete(target, true); } catch { }
        }
    }
}
