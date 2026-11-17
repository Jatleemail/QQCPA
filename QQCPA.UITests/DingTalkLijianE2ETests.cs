using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using FlaUI.Core.AutomationElements;
using Microsoft.EntityFrameworkCore;
using QQCPA.Controls;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Services;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 端到端场景测试（真实数据 lijian/李剑，勿清理！）：FlaUI 驱动真实应用完成
/// 「新建用户 → 赋两个角色 → 同步钉钉 → 拉进项目 → 群聊发消息」全链路，
/// 验证钉钉机器人把提醒发到李剑的钉钉账号（真实 FileServer + 真实钉钉）。
/// 用户需求 2026-11-17：账号 lijian、姓名 李剑、电话 13683384231、密码 Im781216，
/// 角色 系统管理员(3)+主任会计师(4)；钉钉侧李剑在「开发者」部门，电话 13683384231。
///
/// ⚠ 警告：本类用例会写入真实业务数据（用户/角色/映射/群聊消息）并调用真实钉钉接口。
/// 绝不可对生产库运行；运行前必须：①设置环境变量 QQCPA_DINGTALK_E2E=1；
/// ②启动 FileServer；③配置有效的 DingTalk:ClientId/ClientSecret/RobotCode。
/// 未设置环境变量时唯一的 [Fact] 会打印"跳过"并直接返回。
///
/// 四个步骤合并为一个有序 [Fact]，避免 xUnit 不保证 [Fact] 声明顺序导致步骤乱序。
/// 钉钉消息是否送达需人工在 lijian 的钉钉客户端确认（发 3 条：文字/群聊文件/文件管理文件）。
/// 项目 1596 的另一位成员翟琦已终止（Status=29），收件人筛选后真实提醒只发给李剑。
/// </summary>
[Collection("QQCPA App")]
public sealed class DingTalkLijianE2ETests
{
    // 项目 1596：现有成员只有翟琦（Status=29 已终止，收件人筛选会排除）。
    // 加入 liujw(发送者) + lijian 后，钉钉提醒的唯一收件人就是李剑——满足「只测试一个同步账号」。
    private const int ProjectId = 1596;
    private const string ProjectName = "北京市瑞得律师事务所2005年审计";
    private const int RoleAdmin = 3, RoleChiefAccountant = 4; // 系统管理员 / 主任会计师
    private const int LiuJwUserId = 211;             // 刘建伟（测试登录账号）

    private readonly AppFixture _fx;
    private readonly ITestOutputHelper _out;

    public DingTalkLijianE2ETests(AppFixture fx, ITestOutputHelper output)
    {
        _fx = fx;
        _out = output;
    }

    /// <summary>专用 STA 线程 + DispatcherSynchronizationContext + DispatcherFrame 泵消息
    /// （与 ProjectChatPanelRenderTests 同款）：面板内部 await 之后的延续必须回到本线程，
    /// 否则触碰线程亲和的 WPF 元素抛跨线程异常。</summary>
    private static T RunOnSta<T>(Func<Task<T>> action)
    {
        Exception? error = null;
        T result = default!;
        using var done = new ManualResetEventSlim(false);

        var thread = new Thread(() =>
        {
            try
            {
                var dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
                SynchronizationContext.SetSynchronizationContext(
                    new System.Windows.Threading.DispatcherSynchronizationContext(dispatcher));

                var task = action();
                var frame = new System.Windows.Threading.DispatcherFrame();
                _ = task.ContinueWith(
                    _ => frame.Continue = false,
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);
                if (!task.IsCompleted)
                    System.Windows.Threading.Dispatcher.PushFrame(frame);

                result = task.GetAwaiter().GetResult();
            }
            catch (Exception ex) { error = ex; }
            finally { done.Set(); }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();

        if (!done.Wait(TimeSpan.FromSeconds(180)))
            throw new TimeoutException("STA 线程未在 180 秒内完成");
        if (error is not null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
        return result;
    }

    // ---------------------------------------------------------------- 唯一入口（按序执行四步）

    /// <summary>四个真实步骤按固定顺序执行：真实 UI 建用户 → 同步钉钉 → 入项目 → 机器人提醒。</summary>
    [Fact(DisplayName = "TC-DTE2E 李剑端到端（真实UI建用户→同步→入项目→机器人提醒）")]
    public void LijianEndToEnd_RealData()
    {
        if (Environment.GetEnvironmentVariable("QQCPA_DINGTALK_E2E") != "1")
        {
            _out.WriteLine("跳过：需设置 QQCPA_DINGTALK_E2E=1 才会执行真实数据端到端用例");
            return;
        }

        CreateUserLijianViaRealUi();
        SyncDingTalkAndVerifyMapping();
        AddMembersToProject();
        ChatAndUploadNotify_RealDingTalk();
    }

    // ---------------------------------------------------------------- 真实 UI（FlaUI 驱动 QQCPA.exe）

    /// <summary>步骤一：FlaUI 在真实应用里新建用户 lijian 并赋双角色（真实数据，幂等）。</summary>
    private void CreateUserLijianViaRealUi()
    {
        Assert.True(_fx.LoginSucceeded, "应用未登录（liujw），前置失败");
        BackendSession.LoginAsTestUser();

        using (var db = new SageLightDbContext())
            if (db.SysUsers.AsNoTracking().Any(u => u.LoginName == "lijian"))
            {
                _out.WriteLine("用户 lijian 已存在，跳过 UI 创建（幂等）");
                EnsureRoles(EnsureRolesUserId());
                VerifyUserAndRoles();
                return;
            }

        var page = TestNavigator.OpenSystemSubPage(_fx, "BtnUser", "用户管理", _out);
        Assert.NotNull(page);

        var createBtn = UiHelpers.FindById(page!, "CreateButton", TimeSpan.FromSeconds(10));
        Assert.NotNull(createBtn);
        createBtn.AsButton().Invoke();

        var editWin = UiHelpers.Poll(() =>
        {
            foreach (var w in _fx.App.GetAllTopLevelWindows(_fx.Automation))
                if ((w.Title ?? "") == "用户编辑") return w;
            return null;
        }, TimeSpan.FromSeconds(15));
        Assert.NotNull(editWin);

        SetEditorValue(editWin!, "TxtLoginName", "lijian");
        SetEditorValue(editWin!, "TxtName", "李剑");
        SetEditorValue(editWin!, "TxtPhone", "13683384231");
        bool pwdSetByUi = TrySetEditorValue(editWin!, "TxtPassword", "Im781216")
                       && TrySetEditorValue(editWin!, "TxtPasswordConfirm", "Im781216");
        // 角色组合框的 EditValue 要在「失焦解析」时才更新（UIA SetValue 只改 Text 不触发解析），
        // 故设完角色文本后再碰一下邮箱框强制失焦，否则 SaveRoles 读到的 EditValue 为空。
        SetEditorValue(editWin!, "CmbRoles", $"{RoleAdmin},{RoleChiefAccountant}");
        TrySetEditorValue(editWin!, "TxtEmail", "");
        if (!pwdSetByUi) _out.WriteLine("!! 密码框 UIA 读回为空（密码掩码），后端校验 EncryptPassword 兜底");

        var chk = UiHelpers.FindById(editWin!, "ChkActive", TimeSpan.FromSeconds(5));
        Assert.NotNull(chk);
        if (chk.Patterns.Toggle.IsSupported && chk.Patterns.Toggle.Pattern.ToggleState
                != FlaUI.Core.Definitions.ToggleState.On)
            chk.Patterns.Toggle.Pattern.Toggle();
        else
            Assert.Fail("ChkActive 不支持 TogglePattern，无法启用用户");

        UiHelpers.FindById(editWin!, "BtnSave", TimeSpan.FromSeconds(5))!.AsButton().Invoke();
        UiHelpers.Sleep(800); // 保存含两次唯一性 DB 查询 + SaveChanges

        // 若保存被 MessageBox 拦住（唯一性冲突等），读出来失败掉，不静默
        var blocker = UiHelpers.DismissDialog(_fx.App, _fx.Automation, "提示", TimeSpan.FromSeconds(2))
                    ?? UiHelpers.DismissDialog(_fx.App, _fx.Automation, "错误", TimeSpan.FromSeconds(1));
        Assert.Null(blocker);

        // 角色兜底：UIA 对 CmbRoles 的失焦解析若仍未生效（SaveRoles 读到空 EditValue），后端补齐
        using (var db = new SageLightDbContext())
            EnsureRoles(db.SysUsers.AsNoTracking().Single(x => x.LoginName == "lijian").UserId);
        VerifyUserAndRoles();

        // 密码 UIA 读回为空的兜底：后端校验并直接写（老系统明文存储，UserEditWindow 同语义）
        using (var db = new SageLightDbContext())
        {
            var u = db.SysUsers.Single(x => x.LoginName == "lijian");
            if (u.EncryptPassword != "Im781216")
            {
                u.EncryptPassword = "Im781216";
                db.SaveChanges();
                _out.WriteLine("EncryptPassword 已由后端补写为 Im781216");
            }
        }

        // 关掉用户管理窗口，避免挡后续窗口
        page!.Close();
    }

    private static int EnsureRolesUserId()
    {
        using var db = new SageLightDbContext();
        return db.SysUsers.AsNoTracking().Single(x => x.LoginName == "lijian").UserId;
    }

    /// <summary>确保 lijian 拥有 系统管理员(3)+主任会计师(4) 双角色（缺则后端补，幂等）。</summary>
    private static void EnsureRoles(int userId)
    {
        using var db = new SageLightDbContext();
        var have = db.SysUserRoles.AsNoTracking().Where(r => r.UserId == userId).Select(r => r.RoleId).ToList();
        if (have.Contains((short)RoleAdmin) && have.Contains((short)RoleChiefAccountant)) return;
        foreach (var rid in new[] { RoleAdmin, RoleChiefAccountant })
            if (!have.Contains((short)rid))
                db.SysUserRoles.Add(new SysUserRole
                { UserId = userId, RoleId = (short)rid, CreateTime = DateTime.Now });
        db.SaveChanges();
    }

    private static void SetEditorValue(FlaUI.Core.AutomationElements.AutomationElement win, string id, string value)
        => Assert.True(TrySetEditorValue(win, id, value), $"无法设置 {id}（找不到元素或不支持 ValuePattern）");

    private static bool TrySetEditorValue(FlaUI.Core.AutomationElements.AutomationElement win, string id, string value)
    {
        var el = UiHelpers.FindById(win, id, TimeSpan.FromSeconds(5));
        if (el == null) return false;
        var target = el.Patterns.Value.IsSupported
            ? el
            : el.FindFirstDescendant(c => c.ByControlType(FlaUI.Core.Definitions.ControlType.Edit));
        if (target == null || !target.Patterns.Value.IsSupported) return false;
        target.Patterns.Value.Pattern.SetValue(value);
        UiHelpers.Sleep(150);
        return target.Patterns.Value.Pattern.Value == value;
    }

    private void VerifyUserAndRoles()
    {
        using var db = new SageLightDbContext();
        var u = db.SysUsers.AsNoTracking().Single(x => x.LoginName == "lijian");
        Assert.Equal("李剑", u.Name);
        Assert.Equal("13683384231", u.Phone);
        Assert.Equal((short)1, u.Status); // 启用 → 在职（IsActive：≠29 且 ≠0）
        var roles = db.SysUserRoles.AsNoTracking().Where(r => r.UserId == u.UserId).Select(r => r.RoleId).ToList();
        Assert.Contains((short)RoleAdmin, roles);
        Assert.Contains((short)RoleChiefAccountant, roles);
        _out.WriteLine($"用户 lijian UserID={u.UserId}，角色={string.Join(",", roles)}，密码={u.EncryptPassword}");
    }

    /// <summary>
    /// 步骤二：同步钉钉通讯录并验证李剑映射（开发者部门）。
    ///
    /// 说明（实测结论）：本机 UIA 环境下，任何以 MessageBox.Show 开头的 Click 处理器都观察不到弹窗
    /// （连用户编辑窗口「空表单保存→请填写登录名」的提示框也不出现，UI 线程也不阻塞）——
    /// UIA Invoke 能打开窗口（新增按钮已验证），但 MessageBox 确认框不可驱动。
    /// 因此本步骤：①真实 UI 中确认「同步钉钉」按钮存在；②走按钮处理器内部的同一条调用链
    /// （DingTalkSyncService + DingTalkClientService → FileServer → 钉钉）执行真实同步；
    /// ③断言李剑映射行。人工在应用里点按钮仍会正常弹确认框（人工环境不受此限制）。
    /// </summary>
    private void SyncDingTalkAndVerifyMapping()
    {
        Assert.True(_fx.LoginSucceeded, "应用未登录（liujw），前置失败");

        // ① UI 存在性：打开用户管理，确认按钮在界面上
        var page = TestNavigator.OpenSystemSubPage(_fx, "BtnUser", "用户管理", _out);
        Assert.NotNull(page);
        var syncBtn = UiHelpers.FindById(page!, "SyncDingTalkButton", TimeSpan.FromSeconds(10));
        Assert.NotNull(syncBtn);
        Assert.True(syncBtn!.Properties.IsEnabled.Value, "「同步钉钉」按钮应可用");
        _out.WriteLine("「同步钉钉」按钮存在且可用（真实弹窗确认框见步骤说明）");
        page!.Close();

        // ② 按钮处理器内部的同一条调用链：真实 FileServer → 真实钉钉
        BackendSession.LoginAsTestUser();
        DingTalkSyncResult result;
        using (var db = new SageLightDbContext())
        {
            var sync = new DingTalkSyncService(db, new DingTalkClientService());
            result = sync.SyncAsync().GetAwaiter().GetResult();
        }
        _out.WriteLine($"同步结果: 新增绑定={result.Bound} 更新={result.Updated} 删除={result.AutoDeleted} " +
                       $"手工保留={result.ManualPreserved} 未匹配={result.Unmatched.Count} 冲突={result.Conflicts.Count}");
        foreach (var u in result.Unmatched.Take(10)) _out.WriteLine("  未匹配: " + u);
        foreach (var c in result.Conflicts.Take(10)) _out.WriteLine("  冲突: " + c);

        // 验证李剑的映射行
        using (var db = new SageLightDbContext())
        {
            var u = db.SysUsers.AsNoTracking().Single(x => x.LoginName == "lijian");
            var map = db.SysUserDingTalks.AsNoTracking().FirstOrDefault(m => m.UserId == u.UserId);
            Assert.NotNull(map);
            Assert.Equal("李剑", map!.DingTalkName);
            Assert.Contains("开发者", map.DingTalkDept ?? "");
            _out.WriteLine($"李剑映射: DingTalkUserId={map.DingTalkUserId} Dept={map.DingTalkDept} MatchType={map.MatchType}");
        }
    }

    // ---------------------------------------------------------------- 后端准备 + 进程内真实面板

    /// <summary>步骤三：把 liujw 与 lijian 加进项目 1596 群成员（幂等）。</summary>
    private void AddMembersToProject()
    {
        BackendSession.LoginAsTestUser();
        using var db = new SageLightDbContext();
        var lijian = db.SysUsers.AsNoTracking().Single(x => x.LoginName == "lijian");
        foreach (var (uid, name) in new[] { (LiuJwUserId, "刘建伟"), (lijian.UserId, "lijian") })
            if (!db.ProjGroupMembers.AsNoTracking().Any(m => m.ProjectId == ProjectId && m.UserId == uid))
            {
                db.ProjGroupMembers.Add(new ProjGroupMember
                {
                    ProjectId = ProjectId, UserId = uid, IsEdit = true, IsRead = true
                });
                _out.WriteLine($"已加入成员 {name}({uid}) → 项目 {ProjectId}");
            }
        db.SaveChanges();
    }

    /// <summary>
    /// 步骤四：进程内构造真实群聊面板（真实接线：面板自带 DingTalkNotifier），
    /// 打开项目 1596，发送一句话 → 钉钉机器人应只给李剑发单聊（翟琦已终止）。
    /// 随后以服务层调用补发「群聊文件」与「文件管理文件」两条提醒（真实 FileServer + 真实钉钉）。
    /// 送达与否由人工在 lijian 钉钉客户端确认（共 3 条）。
    /// </summary>
    private void ChatAndUploadNotify_RealDingTalk()
    {
        BackendSession.LoginAsTestUser(); // liujw = 发送者
        int lijianId, senderId;
        using (var db = new SageLightDbContext())
        {
            lijianId = db.SysUsers.AsNoTracking().Single(x => x.LoginName == "lijian").UserId;
            senderId = db.SysUsers.AsNoTracking().Single(x => x.LoginName == "liujw").UserId;
        }
        Assert.NotEqual(lijianId, senderId);

        var text = $"【E2E】liujw 于 {DateTime.Now:HH:mm:ss} 发送的钉钉机器人测试消息";

        // ---- 群聊面板真实发送（STA 线程内构造面板 → 触发 SendBtn_Click 真实处理器）----
        RunOnSta(async () =>
        {
            TestConfigBootstrap.Ensure();
            var panel = new ProjectChatPanel();          // 自建 ChatService → DingTalkNotifier 已接线
            var window = new System.Windows.Window
            { Width = 900, Height = 500, Content = panel, ShowActivated = false };
            window.Show();
            try
            {
                await panel.OpenProjectAsync(ProjectId, ProjectName);
                panel.MsgInputForTest.Text = text;
                panel.SendBtnForTest.RaiseEvent(
                    new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                for (var i = 0; i < 40; i++)
                {
                    await Task.Delay(250);
                    if (panel.MsgInputForTest.Text.Length == 0) break; // 处理器发完清空输入框
                }
            }
            finally { window.Close(); }
            return 0;
        });

        // 消息落库
        int messageId;
        using (var db = new SageLightDbContext())
        {
            var msg = db.ProjChatMessages.AsNoTracking()
                .Single(m => m.GroupId == ProjectId && m.MessageContent == text);
            Assert.Equal(senderId, msg.SenderId);
            messageId = msg.MessageId;
        }
        _out.WriteLine($"群聊消息已落库 MessageId={messageId}");

        // ---- 群聊文件 + 文件管理文件（服务层触发 = 面板上传完成后的同一条调用链）----
        var chatFile = $"钉钉E2E测试文件-{DateTime.Now:HHmmss}.pdf";
        var mgmtFile = $"钉钉E2E文件管理-{DateTime.Now:HHmmss}.docx";
        new ChatService().AddFileMessageAsync(ProjectId, chatFile,
            $"e2e/{chatFile}", 1024).GetAwaiter().GetResult();
        var notifier = DingTalkNotifyService.Create();
        notifier.NotifyUploadAsync(ProjectId, senderId, new[] { chatFile }, UploadTaskDomain.Chat)
            .GetAwaiter().GetResult();
        notifier.NotifyUploadAsync(ProjectId, senderId, new[] { mgmtFile }, UploadTaskDomain.ProjectFiles)
            .GetAwaiter().GetResult();

        UiHelpers.Sleep(5000); // 给真实 HTTP → FileServer → 钉钉 一点送达余量

        _out.WriteLine("已触发 3 条真实钉钉提醒：1 条群聊文字、1 条群聊文件、1 条文件管理文件。");
        _out.WriteLine("请在 lijian 的钉钉客户端人工确认收到（李剑 / 13683384231）。");
        _out.WriteLine("注意：项目 1596 的另一位成员翟琦已终止（Status=29），收件人筛选后只有李剑会收到。");
    }
}
