using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using Xunit;

namespace QQCPA.UITests;

/// <summary>
/// COS L2 UI E2E 的七条用例骨架（待激活）。
///
/// **现状**：COS 存储功能已合入 master（2026-11-23 计划 Task 1~8 完成）；本类七条用例仍是
/// 骨架，以 <c>[Fact(Skip = ...)]</c> 标出「待激活」，避免污染常规套件。激活时删除 Skip，
/// 把 <see cref="RequireCosFeature"/> 替换为真实前置守卫，再按每条用例内的「实现步骤」补全代码。
///
/// **可点性策略（来自 Task 4 探针实测，矩阵见 2026-11-24 计划末尾「探针结果」节）**：
/// - 知识库「上传」Tab /「文件管理」窗口的工具栏是 DevExpress <c>BarButtonItem</c>
///   （UIA 呈现为 Button / LightweightBarItemLinkControl）。本机实测 <b>UIA Invoke 能触发
///   ItemClick</b>（知识库搜索页「清除」清空哨兵串自证），故这些入口可走「真实点击 + 驱动
///   文件对话框」。
/// - 项目列表页的 DevExpress 网格对 UIA <b>不暴露可选中行</b>（Grid.RowCount 有值，但
///   Grid.Select/GetRowByIndex 抛 NullReferenceException 或 0 行），右列（群聊 + 文件管理）
///   无法用 UIA 展开；替代入口「新增」在本机 15 秒内也未打开「新增项目」窗。
///
/// **隔离策略（评审 C1）**：除用例 4（知识库真实点击）外，所有上传类用例一律**不走外部
/// FileServer 的客户端服务**（`ChatFileService` / `ChatService`），而是在测试进程内按 L1
/// 的同一拼装方式直接构造服务端服务：
///     var cos = new CosStorageService(bucket, region, secretId, secretKey);      // 2026-11-23 Task 1
///     var svc = new ChatUploadService(localTempRoot, cos, "QQCPA/_test/Chat");    // Task 2 新构造器
/// 再走 Init / AppendChunkAsync / Complete / CreateDirectory / Delete，
/// 把写入限制在 <c>QQCPA/_test/</c> 前缀，绝不碰生产前缀 <c>QQCPA/</c>。
/// `ICosStorage` 与三参 `ChatUploadService` 需等 2026-11-23 计划落地后才存在，故本文件当前
/// 只能以注释记录调用方式，不引用这些尚不存在的类型。
///
/// **键布局（评审 I1，按 2026-11-22 设计 §COS 键布局）**：
/// 聊天 <c>QQCPA/Chat/{projectId}/{rel}</c>、项目文件 <c>QQCPA/ProjectFiles/{projectId}/{rel}</c>、
/// 知识库 <c>QQCPA/Knowledge/...</c>。测试隔离前缀把首个 <c>QQCPA</c> 段替换为
/// <c>QQCPA/_test</c>。**所有域的最终键均标注「待校准」**——以 2026-11-23 实现落地时的
/// `CosKey` / `cosBaseKey` 规则为准。
///
/// **导航渲染断言的半边（评审 I3）**：项目右列/项目文件面板的 UIA 导航不可用，渲染断言改用
/// 进程内构造的既有先例 `ProjectChatPanelRenderTests.cs` 与 `ProjectFilePanelRenderTests.cs`；
/// 知识库上传 Tab 的渲染先例为 `KnowledgeUploadTabUiTests.cs`。
///
/// **清理**：所有测试对象落 <c>QQCPA/_test/</c>；Dispose 删本地临时目录，实现后另删 COS 键
/// （见 Dispose 的 TODO）。DB 侧任务/消息行由实现用例自行清理。
/// </summary>
[Collection("QQCPA App")]
[Trait("Category", "CosUiE2E")]
public class CosUiE2EFacts : IDisposable
{
    /// <summary>测试数据根前缀（可写；生产前缀 QQCPA/ 的只读约束不适用于 _test/）。</summary>
    private const string TestRoot = "QQCPA/_test/";

    /// <summary>现有端到端用例统一使用的项目（见 ChatFolderUploadE2ETests / ProjectFileManageE2ETests）。</summary>
    private const int ProjectId = 52987;

    private readonly AppFixture _fx;

    /// <summary>本用例创建过的 COS 键（实现后由 Dispose 删除）。</summary>
    private readonly List<string> _createdCosKeys = new();

    /// <summary>本用例创建的本地临时目录（Dispose 递归删除）。</summary>
    private readonly List<string> _tempDirs = new();

    public CosUiE2EFacts(AppFixture fx) => _fx = fx;

    // ================================================================== 用例 1

    [Fact(Skip = "待激活：COS 功能已合入 master（worktree-cos-storage），按用例内实现步骤补全后启用", DisplayName = "TC-COSUI-01 聊天文件上传落 COS（QQCPA/_test/Chat/）")]
    public void ChatFileUpload_LandsInCos()
    {
        RequireCosFeature();

        // ------------------ 实现步骤（COS 功能落地后补全） ------------------
        // 探针结论：右列无法经 UIA 展开；为把写入限制在 _test 前缀，**不走外部 FileServer 的
        // ChatFileService / ChatService**，改在测试进程内按 L1 同一拼装直接驱动服务端服务
        // （2026-11-23 计划 Task 2 的测试接线）：
        //     var cos = new CosStorageService(bucket, region, secretId, secretKey);   // Task 1
        //     var localRoot = NewTempDir();                                         // 灾备副本根
        //     var svc = new ChatUploadService(localRoot, cos, "QQCPA/_test/Chat");  // Task 2 构造器
        //
        // 导航渲染断言的半边（UIA 不可达 → 进程内渲染直测，先例 ProjectChatPanelRenderTests.cs）：
        //     在 STA 线程构造 new ProjectChatPanel()，断言上传按钮/消息列表等渲染存在；
        //     与上传字节断言相互独立，二者合起来覆盖「渲染 + 存储」两半。
        //
        // 具体步骤：
        // 1) RequireLogin(); CosTestConfig.RequireCos();
        //    // 本用例不经外部 FileServer；RequireServer() 只在需要端到端复核时加。
        // 2) var run = NewRunPrefix();                       // 不再额外拼 "CosUiE2E/"
        //    var body = new byte[] { ... };
        //    var local = MakeTempFile("cos-chat.txt", body);
        //    var rel = run + "cos-chat.txt";
        // 3) var init = svc.Init(ProjectId, rel, body.Length);
        //    using (var fs = File.OpenRead(local))
        //        await svc.AppendChunkAsync(init.UploadId, 0, fs);
        //    var done = svc.Complete(init.UploadId, ProjectId, rel, body.Length);
        //    Assert.Equal(body.Length, done.Size);
        // 4) var key = TestRoot + "Chat/" + ProjectId + "/" + rel;
        //    // ⚠ 待校准：以 2026-11-23 实现落地的 CosKey/cosBaseKey 规则为准
        //    TrackCosKey(key);
        //    var head = CosReadOnlyAsserts.HeadOrNull(key);
        //    Assert.NotNull(head);
        //    Assert.Equal(body.Length, head!.Size);
        // 5) 导航渲染断言：ProjectChatPanelRenderTests.cs 同款进程内构造与控件断言。
        // 6) 清理：Dispose 删 COS 键 + 本地临时目录；本用例不经客户端，故无 ProjChatMessages 行。
        //    （消息气泡落库/渲染由 ProjectChatPanelRenderTests 与 L1 端点测试覆盖。）
        // -------------------------------------------------------------------
    }

    // ================================================================== 用例 2

    [Fact(Skip = "待激活：COS 功能已合入 master（worktree-cos-storage），按用例内实现步骤补全后启用", DisplayName = "TC-COSUI-02 项目文件上传落 COS（QQCPA/_test/ProjectFiles/）")]
    public void ProjectFileUpload_LandsInCos()
    {
        RequireCosFeature();

        // ------------------ 实现步骤 ------------------
        // 进程内拼装（L1 同一路径，cosBaseKey 换成 _test）：
        //     var svc = new ChatUploadService(NewTempDir(), cos,
        //                                     "QQCPA/_test/ProjectFiles");   // Task 2 构造器
        //
        // 导航渲染断言的半边（UIA 不可达 → 进程内渲染直测，先例 ProjectFilePanelRenderTests.cs）：
        //     STA 线程构造 new ProjectFilePanel()，断言 UploadFileBtn/UploadFolderBtn/DownloadBtn/
        //     DeleteBtn/RefreshBtn/FileGrid 等控件与列结构渲染存在（不调用 LoadAsync，避免外部服务）。
        //
        // 1) RequireLogin(); CosTestConfig.RequireCos();
        // 2) var run = NewRunPrefix();
        //    var body = new byte[] { ... };
        //    var local = MakeTempFile("cos-project.txt", body);
        //    var rel = run + "cos-project.txt";
        // 3) init/chunk/complete 同用例 1，但 projectId=ProjectId，rel=rel：
        //      svc.Init(ProjectId, rel, body.Length) → AppendChunkAsync → Complete(ProjectId, rel)
        // 4) var key = TestRoot + "ProjectFiles/" + ProjectId + "/" + rel;
        //    // ⚠ 待校准：以 2026-11-23 CosKey/cosBaseKey 规则为准
        //    TrackCosKey(key);
        //    Assert.NotNull(CosReadOnlyAsserts.HeadOrNull(key));
        // 5) 导航渲染断言：ProjectFilePanelRenderTests.cs 同款进程内断言。
        // 6) 清理：Dispose 删 COS 键与临时目录。
        // -------------------------------------------------------------------
    }

    // ================================================================== 用例 3

    [Fact(Skip = "待激活：COS 功能已合入 master（worktree-cos-storage），按用例内实现步骤补全后启用", DisplayName = "TC-COSUI-03 项目文件下载内容一致")]
    public void ProjectFileDownload_ContentMatches()
    {
        RequireCosFeature();

        // ------------------ 实现步骤 ------------------
        // 上传侧同样走进程内 ChatUploadService（_test 前缀），下载侧走 2026-11-23 Task 5 新增的
        // 服务端读取（ChatUploadService.OpenReadAsync）或 ICosStorage.GetObjectAsync 直读 COS；
        // **不使用外部 FileServer 的 ChatFileService.DownloadToFileAsync**。
        //
        // 导航渲染断言的半边：ProjectFilePanelRenderTests.cs（进程内渲染直测）。
        //
        // 1) RequireLogin(); CosTestConfig.RequireCos();
        // 2) var run = NewRunPrefix();
        //    var body = new byte[] { ... };                    // 已知内容
        //    var local = MakeTempFile("downloaded-source.bin", body);
        //    var rel = run + "downloaded-source.bin";
        // 3) 用 `new ChatUploadService(tempRoot, cos, "QQCPA/_test/ProjectFiles")` 的
        //    Init/AppendChunkAsync/Complete(ProjectId, rel, body.Length) 先上传；
        //    var key = TestRoot + "ProjectFiles/" + ProjectId + "/" + rel;   // ⚠ 待校准
        // 4) 读回 COS：Task 5 落地后用 svc.OpenReadAsync(...) 取流；
        //    当前可用 CosTestConfig.CreateClient().GetObject 直读 key（只读）；
        //    把读回字节与 body 逐字节比对（SequenceEqual）。
        // 5) 同时断言本地灾备副本 <localRoot>/{ProjectId}/{rel} 与源文件字节一致。
        // 6) 导航渲染断言：ProjectFilePanelRenderTests.cs 同款进程内断言。
        // 7) 清理：Dispose 删 COS 键、本地临时目录与灾备根。
        // -------------------------------------------------------------------
    }

    // ================================================================== 用例 4

    [Fact(Skip = "待激活：COS 功能已合入 master（worktree-cos-storage），按用例内实现步骤补全后启用", DisplayName = "TC-COSUI-04 知识库上传走 HTTP（QQCPA/_test/Knowledge/）")]
    public void KnowledgeUpload_GoesThroughHttp()
    {
        RequireCosFeature();

        // ------------------ 实现步骤 ------------------
        // 探针结论：知识库上传 Tab 的「上传文件」是 BarButtonItem，UIA Invoke 可触发 ItemClick
        // （本机已用同型「清除」自证），因此本用例**保留真实点击路径**。
        //
        // ⚠ 前置（评审补充）：FileServer 须先具备 _test 前缀覆盖机制（2026-11-23 计划待办）。
        //    否则真实点击会把测试对象写进生产前缀 QQCPA/Knowledge/...，违反「零写入生产前缀」。
        //    该机制落地前，本用例的真实点击路径不得执行。
        //
        // 路径 A（真实 UI，需上述 _test 覆盖机制）：
        // 1) RequireServer(); RequireLogin(); CosTestConfig.RequireCos();
        // 2) TestNavigator.OpenKnowledgeOverview(_fx) → BtnSearch → 文件搜索窗 → 切「上传」页签；
        // 3) 点 UIA Name=「上传文件」的 BarButtonItem（ByControlType(Button).And(ByName)）；
        // 4) UiHelpers.DriveFileDialog(_fx.App, _fx.Automation, "选择文件上传", local, "打开")；
        // 5) 等 KnowledgeUploadTab 状态行/列表出现该文件；走 HTTP /api/knowledge/* 通道。
        //
        // 路径 B（降级，仍走进程内 ChatUploadService，不碰外部客户端）：
        //    var svc = new ChatUploadService(NewTempDir(), cos, "QQCPA/_test");  // knowledge cosBaseKey
        //    var rel = "Knowledge/" + run + "cos-knowledge.txt";               // rel 以 Knowledge/ 开头
        //    init/chunk/complete 同上（知识库重载无 projectId）。
        //
        // 断言：COS 出现 TestRoot + "Knowledge/" + rel（⚠ 待校准：以 2026-11-23 实现键规则为准；
        //       知识库无 projectId 段）。
        // 导航渲染断言的半边：知识库上传 Tab 的渲染先例 KnowledgeUploadTabUiTests.cs（进程内 STA）。
        // 清理：删 COS 键 + DB File_Management 测试记录 + 本地临时目录。
        // -------------------------------------------------------------------
    }

    // ================================================================== 用例 5

    [Fact(Skip = "待激活：COS 功能已合入 master（worktree-cos-storage），按用例内实现步骤补全后启用", DisplayName = "TC-COSUI-05 文件删除后 COS 对象消失")]
    public void DeleteFile_RemovesCosObject()
    {
        RequireCosFeature();

        // ------------------ 实现步骤 ------------------
        // 上传与删除都走进程内 ChatUploadService（_test 前缀），不碰外部客户端。
        // 导航渲染断言的半边：ProjectFilePanelRenderTests.cs。
        //
        // 1) RequireLogin(); CosTestConfig.RequireCos();
        // 2) var run = NewRunPrefix();
        //    var body = new byte[] { ... };
        //    var local = MakeTempFile("cos-delete.txt", body);
        //    var rel = run + "cos-delete.txt";
        //    var svc = new ChatUploadService(NewTempDir(), cos, "QQCPA/_test/ProjectFiles");
        // 3) Init/AppendChunkAsync/Complete(ProjectId, rel, body.Length) 先确保对象存在；
        //    var key = TestRoot + "ProjectFiles/" + ProjectId + "/" + rel;   // ⚠ 待校准
        //    Assert.NotNull(CosReadOnlyAsserts.HeadOrNull(key));
        // 4) 删除：svc.Delete(ProjectId, rel)（2026-11-23 Task 4 的 COS 删除路径）；
        //    Assert.Null(CosReadOnlyAsserts.HeadOrNull(key));
        // 5) 断言本地灾备副本同步消失（ChatUploadService.Delete 的本地分支尽力而为）。
        // 6) 导航渲染断言：ProjectFilePanelRenderTests.cs 同款进程内断言。
        // 7) 清理：Dispose 兜底删测试前缀残留。
        // -------------------------------------------------------------------
    }

    // ================================================================== 用例 6

    [Fact(Skip = "待激活：COS 功能已合入 master（worktree-cos-storage），按用例内实现步骤补全后启用", DisplayName = "TC-COSUI-06 新建空文件夹 + dir/ 标记对象")]
    public void CreateEmptyFolder_WritesMarkerObject()
    {
        RequireCosFeature();

        // ------------------ 实现步骤 ------------------
        // 探针结论：ProjectFilePanel **没有**「新建文件夹」按钮（源码事实）；知识库页签的
        // 「新建文件夹」是 BarButtonItem 且会弹 InputBox（模态输入框难驱动）。
        // 故服务端侧直调文件创建接口（2026-11-23 Task 4）：
        //     var svc = new ChatUploadService(NewTempDir(), cos, "QQCPA/_test/ProjectFiles");
        //     svc.CreateDirectory(ProjectId, rel);          // ChatUploadService 公有签名（int, string）
        // 注：若改从客户端侧调用，实际 API 是
        //     ChatFileService.CreateProjectDirectoryAsync(int, string, CancellationToken = default)
        // 本用例走服务端 in-process，不使用客户端服务。
        //
        // 导航渲染断言的半边：ProjectFilePanelRenderTests.cs（进程内渲染直测）。
        //
        // 1) RequireLogin(); CosTestConfig.RequireCos();
        // 2) var run = NewRunPrefix();
        //    var rel = run + "empty-dir";
        //    var key = TestRoot + "ProjectFiles/" + ProjectId + "/" + rel + "/";
        //    // ⚠ 待校准：以 2026-11-23 CosKey/cosBaseKey 规则为准；末尾 / 是 mkdir 标记
        // 3) svc.CreateDirectory(ProjectId, rel);
        // 4) TrackCosKey(key);
        //    var head = CosReadOnlyAsserts.HeadOrNull(key);
        //    Assert.NotNull(head);
        //    Assert.Equal(0, head!.Size);      // dir/ 标记 = 0 字节对象
        // 5) 断言标记对象不可见：ListAll(前缀) 不把它当文件（L1「mkdir 标记不可见」的 UI 侧复核）。
        // 6) 导航渲染断言：ProjectFilePanelRenderTests.cs 同款进程内断言。
        // 7) 清理：删标记对象与本地临时目录。
        // -------------------------------------------------------------------
    }

    // ================================================================== 用例 7

    [Fact(Skip = "待激活：COS 功能已合入 master（worktree-cos-storage），按用例内实现步骤补全后启用", DisplayName = "TC-COSUI-07 同名文件第二次上传自动编号 (1)")]
    public void DuplicateUpload_GetsSuffixOne()
    {
        RequireCosFeature();

        // ------------------ 实现步骤 ------------------
        // 上传走进程内 ChatUploadService（knowledge 的 cosBaseKey = "QQCPA/_test"，rel 以
        // "Knowledge/" 开头 → 最终键 QQCPA/_test/Knowledge/...）。
        // 导航渲染断言的半边：KnowledgeUploadTabUiTests.cs（进程内 STA 渲染）。
        //
        // 1) RequireLogin(); CosTestConfig.RequireCos();
        // 2) var run = NewRunPrefix();
        //    var dir = run;                                  // COS 目录段（不含 "CosUiE2E/" 重复段）
        //    const string fileName = "cos-knowledge.txt";
        //    var rel = "Knowledge/" + dir + fileName;        // 服务端相对路径（知识库无 projectId）
        //    var local1 = MakeTempFile("cos-knowledge.txt", Encoding.UTF8.GetBytes("first"));
        //    var local2 = MakeTempFile("cos-knowledge.txt", Encoding.UTF8.GetBytes("second"));
        //    var svc = new ChatUploadService(NewTempDir(), cos, "QQCPA/_test");   // Task 2 构造器
        // 3) 连续上传两次（Init/AppendChunkAsync/Complete 各一遍；第二次同 rel）：
        //      svc.Init(rel, size1) → AppendChunkAsync → Complete(rel, size1)
        //      svc.Init(rel, size2) → AppendChunkAsync → Complete(rel, size2)
        // 4) var prefix = TestRoot + "Knowledge/" + dir;
        //    // ⚠ 待校准：以 2026-11-23 CosKey/cosBaseKey 规则为准；知识库无 projectId 段
        //    var items = CosReadOnlyAsserts.ListAll(prefix);
        //    Assert.Equal(2, items.Count);
        //    Assert.Contains(items, i => i.Key.EndsWith(fileName));
        //    Assert.Contains(items, i => i.Key.EndsWith("cos-knowledge(1).txt"));  // 命名格式以实现为准
        //
        // ⚠ 已知冲突：当前 ChatUploadService.Complete（Task 2）按 CosKey(rel) 同键覆盖，
        //   不会自动生成 (1)；KnowledgeUploadTab.UploadFileListAsync 上传前还会判存跳过。
        //   若实现仍不改这两处，本用例会红——这正是它要钉住的语义（按 2026-11-23 设计确认：
        //   服务端唯一命名 / 去掉判存跳过二选一）。老系统 FileService.GetUniqueRemoteFileNameAsync
        //   的 baseName(1).ext 可作为命名对齐基准。
        //
        // 5) 导航渲染断言：KnowledgeUploadTabUiTests.cs 同款进程内断言。
        // 6) 清理：删两个 COS 对象 + 本地临时目录。
        // -------------------------------------------------------------------
    }

    // ================================================================== 前置守卫与脚手架

    /// <summary>
    /// 占位守卫（历史）：COS 功能未合入前，七条用例靠本守卫保持红色可见、不静默跳过。
    /// 2026-11-24 合并且实现在 master 后，改用 Fact 的静态 Skip 标出「骨架待激活」；
    /// 激活时删除 Skip 并把本方法体替换为下面的真实前置守卫。
    ///
    /// 实现时把本方法体替换为真实前置守卫（顺序建议）：
    /// <code>
    /// RequireServer();                  // 端到端路径需要 FileServer /healthz 200
    /// CosTestConfig.RequireCos();       // appsettings.local.json 的 Cos:* 可用
    /// RequireLogin();                   // AppFixture 以 liujw 登录成功
    /// // 用例 4（真实点击知识库上传）另需前置：
    /// //   FileServer 须先具备 _test 前缀覆盖机制（2026-11-23 计划待办），否则不得执行真实点击。
    /// // 可选：探测 QQCPA/_test/ 前缀可写（写一个小对象后删掉）。
    /// </code>
    /// </summary>
    private static void RequireCosFeature()
        => Assert.Fail("用例骨架未激活：请按用例内实现步骤补全，并把本守卫替换为真实前置守卫");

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
    private static string NewRunPrefix()
        => $"CosUiE2E-{DateTime.Now:yyyyMMddHHmmss}-{Guid.NewGuid():N}/";

    /// <summary>创建本地临时目录并登记，Dispose 时递归删除。</summary>
    private string NewTempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "qqcpa-cosui-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        _tempDirs.Add(dir);
        return dir;
    }

    /// <summary>创建本地临时文件（目录登记后由 Dispose 递归删除）。</summary>
    private string MakeTempFile(string fileName, byte[] content)
    {
        var dir = NewTempDir();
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
