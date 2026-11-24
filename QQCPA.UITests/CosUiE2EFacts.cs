using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// COS L2 UI E2E 的七条用例骨架（COS 功能未实现，先以占位守卫钉住）。
///
/// **现状**：COS 存储功能尚未实现（见 2026-11-23 计划 Task 1~8），FileServer 仍写本地磁盘。
/// 因此每条用例第一步都调用 <see cref="RequireCosFeature"/> → <c>Assert.Fail</c>；实现者把
/// 该守卫替换为真实前置守卫后，再按每条用例内的「实现步骤」补全代码即可。
///
/// **可点性策略（来自 Task 4 探针实测，矩阵见 2026-11-24 计划末尾「探针结果」节）**：
/// - 知识库「上传」Tab /「文件管理」窗口的工具栏是 DevExpress <c>BarButtonItem</c>
///   （UIA 呈现为 Button / LightweightBarItemLinkControl）。本机实测 <b>UIA Invoke 能触发
///   ItemClick</b>（知识库搜索页「清除」清空哨兵串自证），故这些入口可走「真实点击 + 驱动
///   文件对话框」。
/// - 项目列表页的 DevExpress 网格对 UIA <b>不暴露可选中行</b>（Grid.RowCount 有值，但
///   Grid.Select/GetRowByIndex 抛 NullReferenceException 或 0 行），右列（群聊 + 文件管理）
///   无法用 UIA 展开；替代入口「新增」在本机 15 秒内也未打开「新增项目」窗。故项目文件 /
///   聊天的上传、下载、删除、新建目录一律走「进程内直调同一服务层」——先例
///   ChatFolderUploadE2ETests（ChatUploadManager）与 ProjectFileManageE2ETests
///   （ChatFileService）。若将来项目窗可被自动化打开，再升级为真实点击。
/// - 聊天面板/项目文件面板的入口本身是标准 WPF Button / DevExpress SimpleButton
///   （进程内发现），不是 BarButtonItem。
///
/// **隔离与清理**：所有写入一律落在 COS <c>QQCPA/_test/</c> 前缀，Dispose 清理
/// （同时删本地临时目录；DB 侧消息/任务行由各用例自行清理）。
/// </summary>
[Collection("QQCPA App")]
[Trait("Category", "CosUiE2E")]
public class CosUiE2EFacts : IDisposable
{
    /// <summary>测试数据根前缀（可写；生产前缀 QQCPA/ 的只读约束不适用于 _test/）。</summary>
    private const string TestRoot = "QQCPA/_test/";

    /// <summary>现有端到端用例统一使用的项目（见 ChatFolderUploadE2ETests / ProjectFileManageE2ETests）。</summary>
    private const int ProjectId = 52987;

    private static readonly TimeSpan Terminal = TimeSpan.FromMinutes(10);

    private readonly AppFixture _fx;
    private readonly ITestOutputHelper _out;

    /// <summary>本用例创建过的 COS 键（实现后由 Dispose 删除）。</summary>
    private readonly List<string> _createdCosKeys = new();

    /// <summary>本用例创建的本地临时目录（Dispose 递归删除）。</summary>
    private readonly List<string> _tempDirs = new();

    public CosUiE2EFacts(AppFixture fx, ITestOutputHelper output)
    {
        _fx = fx;
        _out = output;
    }

    // ================================================================== 用例 1

    [Fact(DisplayName = "TC-COSUI-01 聊天文件上传落 COS（QQCPA/_test/Chat/）")]
    public void ChatFileUpload_LandsInCos()
    {
        RequireCosFeature();

        // ------------------ 实现步骤（COS 功能落地后补全） ------------------
        // 探针结论：右列无法经 UIA 展开 → 走进程内直调；入口处理器是
        // ProjectChatPanel.UploadFileBtn_Click → UploadPathsAsync → UploadSingleAsync：
        //     _file.UploadFileAsync(projectId, relativePath, localPath)   // 字节走 /api/chat
        //     _chat.AddFileMessageAsync(projectId, name, rel, size)
        //
        // 1) RequireServer(); RequireLogin(); CosTestConfig.RequireCos();
        // 2) BackendSession.LoginAsTestUser();
        //    var chat = new ChatService();
        //    await chat.EnsureMembersAsync(ProjectId);
        //    Assert.True(chat.CanAccessProjectChat(ProjectId), "liujw 对项目 52987 无群聊权限");
        //    await chat.JoinProjectAsync(ProjectId);
        // 3) var run = NewRunPrefix("Chat");
        //    var local = MakeTempFile("cos-chat.txt", Encoding.UTF8.GetBytes("COS UI E2E chat"));
        //    var rel = "CosUiE2E/" + run + "cos-chat.txt";
        // 4) using var svc = new ChatFileService();                       // 聊天域默认构造函数
        //    var (relOnServer, size) = await svc.UploadFileAsync(ProjectId, rel, local, progress: null);
        //    await chat.AddFileMessageAsync(ProjectId, "cos-chat.txt", relOnServer, size);
        // 5) TrackCosKey(TestRoot + "Chat/" + relOnServer);
        //    var head = CosReadOnlyAsserts.HeadOrNull(TestRoot + "Chat/" + relOnServer);
        //    Assert.NotNull(head);
        //    Assert.Equal(new FileInfo(local).Length, head!.Size);
        // 6) 断言 DB：ProjChatMessages 出现 MessageType=1、FilePath=relOnServer。
        // 7) 清理：删除该消息/任务行；Dispose 删 COS 键与临时目录。
        // -------------------------------------------------------------------
    }

    // ================================================================== 用例 2

    [Fact(DisplayName = "TC-COSUI-02 项目文件上传落 COS（QQCPA/_test/ProjectFiles/）")]
    public void ProjectFileUpload_LandsInCos()
    {
        RequireCosFeature();

        // ------------------ 实现步骤 ------------------
        // 探针结论：项目文件面板经 UIA 不可达 → 进程内直调；与 UI「上传文件」同一服务层：
        // ProjectFilePanel.UploadFileBtn_Click → UploadPathsAsync → UploadFilesInlineAsync：
        //     _file.UploadFileAsync(projectId, rel, localPath, progress, ct)   // /api/projectfiles
        //
        // 1) RequireServer(); RequireLogin(); CosTestConfig.RequireCos();
        // 2) BackendSession.LoginAsTestUser();
        // 3) var run = NewRunPrefix("ProjectFiles");
        //    var local = MakeTempFile("cos-project.txt", Encoding.UTF8.GetBytes("COS UI E2E project"));
        //    var rel = "CosUiE2E/" + run + "cos-project.txt";
        // 4) using var svc = new ChatFileService(null, "projectfiles");
        //    await svc.UploadFileAsync(ProjectId, rel, local, progress: null);
        // 5) TrackCosKey(TestRoot + "ProjectFiles/" + rel);
        //    Assert.NotNull(CosReadOnlyAsserts.HeadOrNull(TestRoot + "ProjectFiles/" + rel));
        // 6) 断言列表刷新可见：可构造 ProjectFilePanel.NavigateToPathAsync(run)（进程内 STA），
        //    或直接 ListAll 断言 COS 清单包含该对象。
        // 7) 清理：Dispose 删 COS 键；必要时删除服务端目录。
        // -------------------------------------------------------------------
    }

    // ================================================================== 用例 3

    [Fact(DisplayName = "TC-COSUI-03 项目文件下载内容一致")]
    public void ProjectFileDownload_ContentMatches()
    {
        RequireCosFeature();

        // ------------------ 实现步骤 ------------------
        // 1) RequireServer(); RequireLogin(); CosTestConfig.RequireCos();
        // 2) 先上传一份已知字节的测试文件（同用例 2），得到 rel 与源字节。
        // 3) 下载走与面板「下载」处理器同一服务层（ProjectFilePanel.DownloadSingleAsync）：
        //      using var svc = new ChatFileService(null, "projectfiles");
        //      var target = Path.Combine(NewTempDir(), "downloaded.bin");
        //      await svc.DownloadToFileAsync(ProjectId, rel, target, new Progress<long>(_ => { }));
        // 4) 内容一致：File.ReadAllBytes(target) 与源字节 SequenceEqual。
        // 5) 与 COS 副本一致：用 COS SDK GetObjectRequest 读回 QQCPA/_test/ProjectFiles/{rel}
        //    （CosReadOnlyAsserts 目前只有 Head/List；实现时补一个只读 GetBytes 辅助，
        //     或在本用例内用 CosTestConfig.CreateClient().GetObject 读取，注意零写入）。
        // 6) 断点续传归 L1（ChatFolderDownloadScenarioTests 先例），本 UI 用例只验完整下载。
        // 7) 清理：删本地临时目录 + COS 测试对象。
        // -------------------------------------------------------------------
    }

    // ================================================================== 用例 4

    [Fact(DisplayName = "TC-COSUI-04 知识库上传走 HTTP（QQCPA/_test/Knowledge/）")]
    public void KnowledgeUpload_GoesThroughHttp()
    {
        RequireCosFeature();

        // ------------------ 实现步骤 ------------------
        // 探针结论：知识库上传 Tab 的「上传文件」是 BarButtonItem，UIA Invoke 可触发 ItemClick
        // （本机已用同型「清除」自证），因此**优先走真实点击**：
        //
        // 路径 A（真实 UI）：
        // 1) RequireServer(); RequireLogin(); CosTestConfig.RequireCos();
        // 2) TestNavigator.OpenKnowledgeOverview(_fx, _out) → BtnSearch → 文件搜索窗 → 切「上传」页签；
        // 3) 点 UIA Name=「上传文件」的 BarButtonItem（ByControlType(Button).And(ByName)）；
        // 4) UiHelpers.DriveFileDialog(_fx.App, _fx.Automation, "选择文件上传", local, "打开")；
        // 5) 等 KnowledgeUploadTab 状态行/列表出现该文件（可轮询 StatusText 或表格行）。
        //
        // 路径 B（降级，若文件对话框无法驱动）：
        //    BackendSession.LoginAsTestUser();
        //    using var http = new KnowledgeFileService();
        //    await http.UploadFileAsync(rel, local);      // /api/knowledge/* 分块通道
        //
        // 断言：COS 出现 QQCPA/_test/Knowledge/... 对象（键映射以 2026-11-23 实现落地时校准；
        //       本用例按设计目标使用 TestRoot + "Knowledge/" 前缀），并断言请求走 HTTP：
        //       可在 FileServer 侧或通过「FTP 目录无新增文件」证明走的是 HTTP 通道。
        // 清理：删 COS 键 + DB File_Management 测试记录 + 本地临时目录。
        // -------------------------------------------------------------------
    }

    // ================================================================== 用例 5

    [Fact(DisplayName = "TC-COSUI-05 文件删除后 COS 对象消失")]
    public void DeleteFile_RemovesCosObject()
    {
        RequireCosFeature();

        // ------------------ 实现步骤 ------------------
        // 1) RequireServer(); RequireLogin(); CosTestConfig.RequireCos();
        // 2) 先上传一份项目文件（同用例 2），断言 COS 存在。
        // 3) 删除走与面板「删除」处理器同一服务层（ProjectFilePanel.DeleteBtn_Click）：
        //      using var svc = new ChatFileService(null, "projectfiles");
        //      await svc.DeleteAsync(ProjectId, rel);
        //    // 知识库删除则对应 FileService.DeleteFileAsync / KnowledgeFileRecords 清理。
        // 4) 断言 COS：Assert.Null(CosReadOnlyAsserts.HeadOrNull(TestRoot + "ProjectFiles/" + rel));
        // 5) 断言本地副本消失（COS 实现后本地灾备副本同步删除；若保留灾备需按设计确认语义）。
        // 6) 清理：Dispose 兜底删除测试前缀下可能残留的对象。
        // -------------------------------------------------------------------
    }

    // ================================================================== 用例 6

    [Fact(DisplayName = "TC-COSUI-06 新建空文件夹 + dir/ 标记对象")]
    public void CreateEmptyFolder_WritesMarkerObject()
    {
        RequireCosFeature();

        // ------------------ 实现步骤 ------------------
        // 探针结论：ProjectFilePanel **没有**「新建文件夹」按钮（源码事实：工具栏只有
        // 上传文件/上传文件夹/下载/删除/刷新）；知识库页签的「新建文件夹」是 BarButtonItem
        // 且会弹 InputBox（模态输入框难驱动）。故本项目文件用例走进程内直调 mkdir 端点：
        //      using var svc = new ChatFileService(null, "projectfiles");
        //      await svc.CreateDirectoryAsync(ProjectId, "CosUiE2E/" + run + "empty-dir");
        //
        // 1) RequireServer(); RequireLogin(); CosTestConfig.RequireCos();
        // 2) BackendSession.LoginAsTestUser();
        // 3) var run = NewRunPrefix("ProjectFiles");
        //    var dirKey = TestRoot + "ProjectFiles/CosUiE2E/" + run + "empty-dir/";
        // 4) 调用 mkdir（/api/projectfiles/mkdir）。
        // 5) TrackCosKey(dirKey);
        //    var head = CosReadOnlyAsserts.HeadOrNull(dirKey);
        //    Assert.NotNull(head);
        //    Assert.Equal(0, head!.Size);        // dir/ 标记 = 0 字节对象
        // 6) 断言标记对象不可见：ListAll(".../empty-dir/")（不带 delimiter）不应把 dir/ 当成文件
        //    （L1「mkdir 标记对象不可见」的 UI 侧复核），或面板清单里显示目录而非文件。
        // 7) 清理：删标记对象与目录（如有子对象）。
        // -------------------------------------------------------------------
    }

    // ================================================================== 用例 7

    [Fact(DisplayName = "TC-COSUI-07 同名文件第二次上传自动编号 (1)")]
    public void DuplicateUpload_GetsSuffixOne()
    {
        RequireCosFeature();

        // ------------------ 实现步骤 ------------------
        // 1) RequireServer(); RequireLogin(); CosTestConfig.RequireCos();
        // 2) 同一相对路径连续上传两次（走 KnowledgeFileService / /api/knowledge）：
        //      using var http = new KnowledgeFileService();
        //      await http.UploadFileAsync(rel, local1);
        //      await http.UploadFileAsync(rel, local2);   // 同名
        // 3) 目标前缀下列表断言恰好 2 个对象：
        //      var items = CosReadOnlyAsserts.ListAll(TestRoot + "Knowledge/" + dir);
        //      Assert.Equal(2, items.Count);
        //      Assert.Contains(items, i => i.Key.EndsWith("cos-knowledge.txt"));
        //      Assert.Contains(items, i => i.Key.EndsWith("cos-knowledge(1).txt"));  // 或「名 (1).ext」
        //    具体命名格式以 2026-11-23 实现落地时为准（老系统 FileService.GetUniqueRemoteFileNameAsync
        //    用 baseName(1).ext，可作为对齐基准）。
        //
        // ⚠ 已知冲突：当前 KnowledgeUploadTab.UploadFileListAsync 上传前会 GetExistingAsync 判存并跳过，
        //   第二次同名上传不会产生新对象；若实现仍保留判存跳过，本用例会红——这正是它要钉住的语义：
        //   要么服务端返回唯一名，要么 UI 侧去掉判存跳过（按 2026-11-23 设计确认）。
        //
        // 清理：删两个 COS 对象 + DB 记录 + 本地临时目录。
        // -------------------------------------------------------------------
    }

    // ================================================================== 前置守卫与脚手架

    /// <summary>
    /// 占位守卫：COS 功能未实现时，七条用例全部保持红色可见（不静默 Skip）。
    ///
    /// 实现时把本方法体替换为真实前置守卫（顺序建议）：
    /// <code>
    /// RequireServer();                  // FileServer /healthz 200（已切 COS 存储）
    /// CosTestConfig.RequireCos();       // appsettings.local.json 的 Cos:* 可用
    /// RequireLogin();                   // AppFixture 以 liujw 登录成功
    /// // 可选：探测 QQCPA/_test/ 前缀可写（写一个小对象后删掉）
    /// </code>
    /// </summary>
    private static void RequireCosFeature()
        => Assert.Fail("COS 功能未实现（2026-11-23 计划 Task 1~8），实现后启用本用例");

    /// <summary>FileServer 在线守卫（沿用 ProjectFileManageE2ETests.RequireServer 的既有模式）。</summary>
    private static void RequireServer()
    {
        using var http = new HttpClient { BaseAddress = new Uri("http://localhost:5000") };
        var resp = http.GetAsync("/healthz").GetAwaiter().GetResult();
        Assert.True(resp.IsSuccessStatusCode, "FileServer 未在线：先启动 QQCPA.FileServer");
    }

    private void RequireLogin()
        => Assert.True(_fx.LoginSucceeded, $"前置登录失败：{_fx.LaunchError}");

    /// <summary>生成本次运行的唯一前缀（含分隔目录，便于整目录清理）。</summary>
    private static string NewRunPrefix(string domain)
        => $"CosUiE2E-{DateTime.Now:yyyyMMddHHmmss}-{Guid.NewGuid():N}/";

    /// <summary>创建本地临时文件并登记该目录，Dispose 时递归删除。</summary>
    private string MakeTempFile(string fileName, byte[] content)
    {
        var dir = Path.Combine(Path.GetTempPath(), "qqcpa-cosui-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        _tempDirs.Add(dir);
        var path = Path.Combine(dir, fileName);
        File.WriteAllBytes(path, content);
        return path;
    }

    /// <summary>登记一个待清理的 COS 键（实现后 Dispose 会逐个删除；404 视为已清理）。</summary>
    private void TrackCosKey(string key)
    {
        if (!_createdCosKeys.Contains(key)) _createdCosKeys.Add(key);
    }

    public void Dispose()
    {
        // TODO(实现时)：COS 功能落地后在这里删除 _createdCosKeys 与 _test/ 下按本用例前缀
        // 列举到的对象（同步 DeleteObject；404/NoSuchKey 忽略，可并发）。
        // 现在功能未落地，_createdCosKeys 必为空，故不执行任何 COS 写操作。
        foreach (var dir in _tempDirs)
        {
            try { Directory.Delete(dir, true); } catch { }
        }
        _tempDirs.Clear();
    }
}
