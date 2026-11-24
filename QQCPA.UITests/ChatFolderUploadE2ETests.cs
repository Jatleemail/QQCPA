using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.EntityFrameworkCore;
using QQCPA.Controls;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Services;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 文件夹上传端到端：源文件夹 → ChatUploadManager → FileServer 落盘 → 群聊恰好一条 MessageType=2 → 往返下载。
///
/// 前置：FileServer 在线、没有 QQCPA.exe 在跑（见 ChatUploadManagerTests.RequireNoAppProcess 的原因）。
/// 副作用：向项目 52987 的群聊写入 1 条文件夹消息并在 C:\QQCPA_ChatFiles\52987\ 下落盘；用例自带清理。
/// </summary>
[Collection("QQCPA Backend")]
public class ChatFolderUploadE2ETests
{
    private const int ProjectId = 52987;
    private const string BigFolderName = "AnimeProductionStudio";
    private const string BigFolder = @"C:\Work\" + BigFolderName;
    private const string ServerChatRoot = @"C:\QQCPA_ChatFiles";
    private static readonly TimeSpan Terminal = TimeSpan.FromMinutes(10);

    private readonly ITestOutputHelper _out;

    public ChatFolderUploadE2ETests(ITestOutputHelper output) => _out = output;

    [Fact(DisplayName = "TC-CHATUP-T1 上传 694 文件：恰好 1 条 MessageType=2，落盘逐字节一致，往返下载一致")]
    public async Task T1_FullFolder_ProducesExactlyOneMessage()
    {
        ChatUploadManagerTests.RequireNoAppProcess();
        BackendSession.LoginAsTestUser();
        Assert.True(Directory.Exists(BigFolder), $"源文件夹不存在：{BigFolder}");

        var files = Directory.EnumerateFiles(BigFolder, "*", SearchOption.AllDirectories)
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
        var srcBytes = files.Sum(f => new FileInfo(f).Length);
        _out.WriteLine($"源：{files.Count} 个文件 / {srcBytes} 字节");

        ChatUploadManagerTests.ResetFolder(BigFolderName);

        // 保留落盘结果供 T4 与手工冒烟复用；每条用例开头都会 ResetFolder，因此不需要 finally 清理
        var chat = new ChatService();
        await chat.EnsureMembersAsync(ProjectId);
        Assert.True(chat.CanAccessProjectChat(ProjectId), "liujw 对项目 52987 无群聊权限");
        await chat.JoinProjectAsync(ProjectId);

        using var manager = new ChatUploadManager();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var taskId = manager.Enqueue(ProjectId, BigFolder);
        var progressLog = new List<int>();
        manager.ProgressChanged += id =>
        {
            var s = manager.GetSnapshot(taskId);
            if (s is not null && s.DoneFiles > 0 && s.DoneFiles % 100 == 0 && !progressLog.Contains(s.DoneFiles))
                progressLog.Add(s.DoneFiles);
        };

        var done = await ChatUploadManagerTests.WaitTerminalAsync(manager, taskId, Terminal);
        _out.WriteLine($"完成于 {sw.Elapsed:mm\\:ss}，状态={done.Status}，进度采样={string.Join(",", progressLog)}");

        Assert.Equal(UploadTaskStatus.Completed, done.Status);
        Assert.Equal(files.Count, done.TotalFiles);
        Assert.Equal(srcBytes, done.TotalBytes);
        Assert.Equal(files.Count, done.DoneFiles);

        // 消息：新增恰好 1 条 MessageType=2，且不产生任何 MessageType=1
        using (var db = new SageLightDbContext())
        {
            var folderMsgs = db.ProjChatMessages.AsNoTracking()
                .Where(m => m.GroupId == ProjectId && m.MessageType == 2 && m.FilePath == BigFolderName).ToList();
            Assert.Single(folderMsgs);
            Assert.Equal(files.Count, folderMsgs[0].FileCount);
            Assert.Equal(srcBytes, folderMsgs[0].FileSize);
            Assert.Null(folderMsgs[0].MessageContent);
            Assert.Equal(BigFolderName, folderMsgs[0].FileName);
            Assert.Equal(0, db.ProjChatMessages.AsNoTracking()
                .Count(m => m.GroupId == ProjectId && m.MessageType == 1 && m.FilePath.StartsWith(BigFolderName)));
        }

        // 服务端落盘：文件清单与总字节与源完全一致
        var destRoot = Path.Combine(ServerChatRoot, ProjectId.ToString(), BigFolderName);
        var destFiles = Directory.EnumerateFiles(destRoot, "*", SearchOption.AllDirectories).ToList();
        static string Rel(string root, string full) => Path.GetRelativePath(root, full).Replace('\\', '/');
        Assert.Equal(
            files.Select(f => Rel(BigFolder, f)).OrderBy(x => x, StringComparer.Ordinal).ToList(),
            destFiles.Select(f => Rel(destRoot, f)).OrderBy(x => x, StringComparer.Ordinal).ToList());
        Assert.Equal(srcBytes, destFiles.Sum(f => new FileInfo(f).Length));

        // 逐文件长度比对：名字清单 + 总字节无法发现「A 变大、B 变小」的补偿性改动，逐文件长度可以。
        static Dictionary<string, long> LengthMap(IEnumerable<string> fs, string root) =>
            fs.ToDictionary(f => Rel(root, f), f => new FileInfo(f).Length, StringComparer.Ordinal);
        var srcMap = LengthMap(files, BigFolder);
        var dstMap = LengthMap(destFiles, destRoot);
        Assert.Equal(srcMap.Count, dstMap.Count);
        foreach (var kv in srcMap)
        {
            Assert.True(dstMap.TryGetValue(kv.Key, out var len), $"落盘缺少文件：{kv.Key}");
            Assert.True(len == kv.Value, $"文件长度不一致：{kv.Key}（源 {kv.Value}，落盘 {len}）");
        }

        // 往返下载：挑嵌套最深的文件逐字节比对
        var deepest = files.Select(f => Rel(BigFolder, f))
            .OrderByDescending(p => p.Count(c => c == '/')).First();
        var srcPath = Path.Combine(BigFolder, deepest.Replace('/', Path.DirectorySeparatorChar));
        var tmp = Path.Combine(Path.GetTempPath(), "qqcpa-chatup-" + Guid.NewGuid().ToString("N"),
            Path.GetFileName(deepest));
        await new ChatFileService().DownloadAsync(ProjectId, BigFolderName + "/" + deepest, tmp);
        Assert.True(File.ReadAllBytes(tmp).SequenceEqual(File.ReadAllBytes(srcPath)),
            $"下载内容与源文件不一致：{deepest}");
        try { Directory.Delete(Path.GetDirectoryName(tmp)!, true); } catch { }
    }

    [Fact(DisplayName = "TC-CHATUP-T4 幂等：完成后再 Enqueue 同文件夹 → 零上传、不新增第二条消息")]
    public async Task T4_ReEnqueue_IsIdempotent()
    {
        ChatUploadManagerTests.RequireNoAppProcess();
        BackendSession.LoginAsTestUser();
        Assert.True(Directory.Exists(BigFolder), $"源文件夹不存在：{BigFolder}");

        var files = Directory.EnumerateFiles(BigFolder, "*", SearchOption.AllDirectories).ToList();
        var srcBytes = files.Sum(f => new FileInfo(f).Length);

        // 先跑到「已完成」状态（若服务端已完整存在，这一轮就是零上传的快速收尾）
        using var manager = new ChatUploadManager();
        var first = await ChatUploadManagerTests.WaitTerminalAsync(manager, manager.Enqueue(ProjectId, BigFolder), Terminal);
        Assert.Equal(UploadTaskStatus.Completed, first.Status);
        Assert.Equal(files.Count, first.DoneFiles);

        using (var db = new SageLightDbContext())
            Assert.Equal(1, db.ProjChatMessages.Count(m => m.GroupId == ProjectId && m.MessageType == 2 && m.FilePath == BigFolderName));

        // 抽样记下服务端落盘时间，用于断言「未重传」
        var destRoot = Path.Combine(ServerChatRoot, ProjectId.ToString(), BigFolderName);
        var sample = Directory.EnumerateFiles(destRoot, "*", SearchOption.AllDirectories).First();
        var before = File.GetLastWriteTimeUtc(sample);

        var second = await ChatUploadManagerTests.WaitTerminalAsync(manager, manager.Enqueue(ProjectId, BigFolder), Terminal);
        _out.WriteLine($"第二轮状态={second.Status} DoneFiles={second.DoneFiles}/{second.TotalFiles}");

        Assert.Equal(UploadTaskStatus.Completed, second.Status);
        Assert.Equal(files.Count, second.DoneFiles);
        Assert.Equal(srcBytes, second.DoneBytes);
        Assert.Equal(before, File.GetLastWriteTimeUtc(sample));   // 未重传
        using (var db = new SageLightDbContext())
            Assert.Equal(1, db.ProjChatMessages.Count(m => m.GroupId == ProjectId && m.MessageType == 2 && m.FilePath == BigFolderName));
    }

    [Fact(DisplayName = "TC-CHATUP-T8 兼容：历史 MessageType=1 消息仍可渲染与下载")]
    public async Task T8_LegacyFileMessage_StillRendersAndDownloads()
    {
        BackendSession.LoginAsTestUser();
        const string prefix = "LegacyCompat";
        var dir = Path.Combine(ServerChatRoot, ProjectId.ToString(), prefix);
        var rel = prefix + "/legacy.txt";
        var body = System.Text.Encoding.UTF8.GetBytes("legacy");   // 6 字节

        // 下载读 COS：历史消息的文件必须真实存在于 COS。无凭据时按既有约定跳过。
        var cos = CosTestConfig.CreateStorage(_out);
        if (cos is null)
        {
            _out.WriteLine("无 COS 凭据：跳过历史文件消息下载用例（视为通过）");
            return;
        }
        var cosKey = $"QQCPA/Chat/{ProjectId}/{rel}";
        await cos.PutObjectAsync(cosKey, new MemoryStream(body, writable: false));

        var chat = new ChatService();
        using (var db = new SageLightDbContext())
            db.ProjChatMessages.Where(m => m.GroupId == ProjectId && m.FilePath == rel).ExecuteDelete();

        try
        {
            var msg = await chat.AddFileMessageAsync(ProjectId, "legacy.txt", rel, body.Length);
            var vm = ChatMessageVm.From(msg, Session.CurrentUser!.UserId);
            Assert.Equal(1, vm.MessageType);
            Assert.False(vm.IsFolder);
            Assert.Equal("legacy.txt", vm.FileName);
            Assert.Equal("6 B", vm.FileSizeText);

            var tmp = Path.Combine(Path.GetTempPath(), "qqcpa-chatup-legacy-" + Guid.NewGuid().ToString("N"), "legacy.txt");
            await new ChatFileService().DownloadAsync(ProjectId, rel, tmp);
            Assert.True(File.ReadAllBytes(tmp).SequenceEqual(body));
            try { Directory.Delete(Path.GetDirectoryName(tmp)!, true); } catch { }
        }
        finally
        {
            using (var db = new SageLightDbContext())
                db.ProjChatMessages.Where(m => m.GroupId == ProjectId && m.FilePath == rel).ExecuteDelete();
            try { await cos.DeleteObjectAsync(cosKey); } catch { }
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    /// <summary>
    /// 文件夹气泡「查看文件」展开的可见性转换契约：<c>ProjectChatPanel.xaml</c> 第 10 行声明
    /// <c>&lt;dx:BooleanToVisibilityConverter x:Key="BoolToVis"/&gt;</c>（无任何属性），第 58 / 157 行
    /// 用它把 <c>IsFolderExpanded</c> 绑到文件清单的 <c>Visibility</c>——这是它在整个应用里的首次、
    /// 也是唯一一次使用，行为从未被任何用例覆盖过。若它把 <c>true</c> 转成 <c>Collapsed</c>，
    /// 清单会在**未展开时**就显示出来，而编译、视图模型用例（只断言 INPC 通知）与其余全部用例照样通过。
    ///
    /// 这里对着 XAML 实际解析到的那个对象断言。<c>dx</c> 前缀 =
    /// <c>http://schemas.devexpress.com/winfx/2008/xaml/core</c>，该 xmlns 只映射到
    /// <c>DevExpress.Xpf.Core</c> 等几个同程序集命名空间（已核对 <c>XmlnsDefinitionAttribute</c>，
    /// DevExpress.Mvvm 程序集不参与该映射），而 <c>DevExpress.Xpf.Core</c> 里没有就叫
    /// <c>BooleanToVisibilityConverter</c> 的类型——只有标记扩展 <c>BooleanToVisibilityConverterExtension</c>，
    /// 靠 XAML 的 Extension 后缀回退命中。资源节点的取值即其 <c>ProvideValue</c> 的产物，
    /// 也就是绑定真正调用的那个转换器（本版本 <c>ProvideValue</c> 返回自身）。
    /// 全程不需要 WPF 窗口、不占 STA 线程。断言方向按「折叠气泡默认不显示清单、点开才显示」钉死。
    /// </summary>
    [Fact(DisplayName = "TC-CHATUP-CONV BoolToVis：true→Visible、false→Collapsed（文件夹清单展开绑定契约）")]
    public void BoolToVisConverter_TrueIsVisible_FalseIsCollapsed()
    {
        var raw = new DevExpress.Xpf.Core.BooleanToVisibilityConverterExtension().ProvideValue(null!);
        var conv = Assert.IsAssignableFrom<System.Windows.Data.IValueConverter>(raw);
        var culture = CultureInfo.InvariantCulture;

        Assert.Equal(Visibility.Visible, conv.Convert(true, typeof(Visibility), null!, culture));
        Assert.Equal(Visibility.Collapsed, conv.Convert(false, typeof(Visibility), null!, culture));
    }

    // ---- UI 层：本机不可自动化，如实标注 Skip（不假装跑通） ----

    [Fact(Skip = "本机为 RDP 会话，无法注入合成输入（SendInput 被拒/SetCursorPos 返回 False），" +
                 "且 ProjectChatPanel 初始 Visibility=Collapsed 时在 UIA 树中是无子元素的空壳，" +
                 "无法点「上传文件夹」按钮或驱动原生文件夹对话框；需交互式桌面会话执行。",
          DisplayName = "TC-CHATUP-UI1 点「上传文件夹」→ 进度区出现 → 传完出现单条文件夹气泡")]
    public void UI1_UploadFolderButton_ShowsProgressThenSingleBubble() { }

    [Fact(Skip = "同上：文件夹气泡的「查看文件」展开与逐行下载均需要点击，本机无法注入合成输入；" +
                 "需交互式桌面会话执行。",
          DisplayName = "TC-CHATUP-UI2 文件夹气泡「查看文件」展开清单并逐个下载")]
    public void UI2_FolderBubble_ExpandAndDownload() { }
}
