using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls.Primitives;
using DevExpress.Xpf.Editors;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using QQCPA.Views.CustomerManagement;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// QQCPA（WPF）界面 CRUD（窗口级 STA 直测）：构造真实 CustomerWindow /
/// SalesChannelWindow，填写真实 DevExpress 控件并触发真实按钮处理器，验证
/// 新增 / 修改 / 删除落库。本机 UIA 对 DevExpress BarManager 工具栏不暴露任何子元素
/// （实测 BarManager raw descendants=0），外部 FlaUI 无法点击列表页新增/编辑/删除，
/// 故列表页导航/渲染由 FlaUI 用例覆盖，窗口级 CRUD 走本类。
/// 数据前缀 UITEST_UI_，结束物理清理。
/// </summary>
[Collection("QQCPA Backend")]
public sealed class WpfWindowUiCrudTests : IDisposable
{
    private const string Prefix = "UITEST_UI_";
    private readonly ITestOutputHelper _out;

    public WpfWindowUiCrudTests(ITestOutputHelper output)
    {
        _out = output;
        TestConfigBootstrap.Ensure();
        BackendSession.LoginAsTestUser();
        CleanupLeftovers();
    }

    [Fact(DisplayName = "TC-UI-CUST-01 客户窗口界面完整增改删")]
    public void CustomerWindow_FullCrud()
    {
        Session.CurrentModuleId = BackendSession.CustomerModuleId;
        var name = Prefix + "客户_" + Guid.NewGuid().ToString("N")[..8];
        var editedName = name + "_改";
        int custId = 0;

        try
        {
            // 新增：两步向导（基本信息 → 确认创建）
            FlowWindowTestKit.RunOnSta(() =>
            {
                var win = new CustomerWindow(null, BackendSession.CustomerModuleId);
                using var closer = new UiAutoDialogCloser();
                try
                {
                    ((TextEdit)win.FindName("TxtName")).Text = name;
                    Click(win, "BtnNextStep");
                    Click(win, "BtnWizardSave");
                    WaitDialog(closer, "保存成功");
                }
                finally { try { win.Close(); } catch { } }
            });

            using (var db = new SageLightDbContext())
            {
                var saved = db.CustOrganizations.AsNoTracking().SingleOrDefault(c => c.Name == name);
                Assert.NotNull(saved);
                Assert.Equal((short)44, saved!.Status);
                custId = saved.CustId;
            }
            _out.WriteLine($"界面新增客户 CustID={custId} Name={name}");

            // 修改：打开已有客户窗口 → 修改 → 改名称 → 保存
            FlowWindowTestKit.RunOnSta(() =>
            {
                var entity = LoadCustomer(custId);
                var win = new CustomerWindow(entity, BackendSession.CustomerModuleId);
                using var closer = new UiAutoDialogCloser();
                try
                {
                    Click(win, "BtnToolbarModify");
                    ((TextEdit)win.FindName("TxtName")).Text = editedName;
                    Click(win, "BtnToolbarSave");
                    WaitDialog(closer, "保存成功");
                }
                finally { try { win.Close(); } catch { } }
            });

            using (var db = new SageLightDbContext())
            {
                var updated = db.CustOrganizations.AsNoTracking().Single(c => c.CustId == custId);
                Assert.Equal(editedName, updated.Name);
            }
            _out.WriteLine($"界面修改客户 CustID={custId} → {editedName}");

            // 删除：确认框（确定）→ 状态置 0（终止）→ 删除成功
            FlowWindowTestKit.RunOnSta(() =>
            {
                var entity = LoadCustomer(custId);
                var win = new CustomerWindow(entity, BackendSession.CustomerModuleId);
                using var closer = new UiAutoDialogCloser();
                try
                {
                    Click(win, "BtnToolbarDelete");
                    WaitDialog(closer, "删除成功");
                }
                finally { try { win.Close(); } catch { } }
            });

            using (var db = new SageLightDbContext())
            {
                var deleted = db.CustOrganizations.AsNoTracking().Single(c => c.CustId == custId);
                Assert.Equal((short)0, deleted.Status);
            }
            _out.WriteLine($"界面删除客户 CustID={custId} → Status=0");
        }
        finally
        {
            // 物理清理测试行（界面删除是软删除置 0）
            try
            {
                using var db = new SageLightDbContext();
                var c = db.CustOrganizations.Find(custId);
                if (c != null) { db.CustOrganizations.Remove(c); db.SaveChanges(); }
            }
            catch { }
        }
    }

    [Fact(DisplayName = "TC-UI-CHAN-01 销售渠道窗口界面完整增改删")]
    public void ChannelWindow_FullCrud()
    {
        Session.CurrentModuleId = BackendSession.ChannelModuleId;
        var name = Prefix + "渠道_" + Guid.NewGuid().ToString("N")[..8];
        var editedName = name + "_改";
        int channelId = 0;

        try
        {
            // 新增：新窗自动进入编辑态
            FlowWindowTestKit.RunOnSta(() =>
            {
                var win = new SalesChannelWindow(null, BackendSession.ChannelModuleId);
                using var closer = new UiAutoDialogCloser();
                try
                {
                    ((TextEdit)win.FindName("TxtName")).Text = name;
                    Click(win, "BtnToolbarSave");
                    WaitDialog(closer, "保存成功");
                }
                finally { try { win.Close(); } catch { } }
            });

            using (var db = new SageLightDbContext())
            {
                var saved = db.CustChannels.AsNoTracking().SingleOrDefault(c => c.Name == name);
                Assert.NotNull(saved);
                channelId = saved!.ChannelId;
            }
            _out.WriteLine($"界面新增渠道 ChannelID={channelId} Name={name}");

            // 修改
            FlowWindowTestKit.RunOnSta(() =>
            {
                var entity = LoadChannel(channelId);
                var win = new SalesChannelWindow(entity, BackendSession.ChannelModuleId);
                using var closer = new UiAutoDialogCloser();
                try
                {
                    Click(win, "BtnToolbarModify");
                    ((TextEdit)win.FindName("TxtName")).Text = editedName;
                    Click(win, "BtnToolbarSave");
                    WaitDialog(closer, "保存成功");
                }
                finally { try { win.Close(); } catch { } }
            });

            using (var db = new SageLightDbContext())
            {
                var updated = db.CustChannels.AsNoTracking().Single(c => c.ChannelId == channelId);
                Assert.Equal(editedName, updated.Name);
            }
            _out.WriteLine($"界面修改渠道 ChannelID={channelId} → {editedName}");

            // 删除：确认框 → 删除成功
            FlowWindowTestKit.RunOnSta(() =>
            {
                var entity = LoadChannel(channelId);
                var win = new SalesChannelWindow(entity, BackendSession.ChannelModuleId);
                using var closer = new UiAutoDialogCloser();
                try
                {
                    Click(win, "BtnToolbarDelete");
                    WaitDialog(closer, "删除成功");
                }
                finally { try { win.Close(); } catch { } }
            });

            using (var db = new SageLightDbContext())
            {
                Assert.Null(db.CustChannels.AsNoTracking().SingleOrDefault(c => c.ChannelId == channelId));
            }
            _out.WriteLine($"界面删除渠道 ChannelID={channelId} ✓");
        }
        finally { try { CleanupLeftovers(); } catch { } }
    }

    private static CustomerWindow? _dummy;

    private static CustOrganization LoadCustomer(int id)
    {
        using var db = new SageLightDbContext();
        return db.CustOrganizations.AsNoTracking().Single(c => c.CustId == id);
    }

    private static CustChannel LoadChannel(int id)
    {
        using var db = new SageLightDbContext();
        return db.CustChannels.AsNoTracking().Single(c => c.ChannelId == id);
    }

    private static void Click(Window win, string buttonName)
    {
        var btn = win.FindName(buttonName) as UIElement;
        Assert.NotNull(btn);
        try
        {
            btn!.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        }
        catch (InvalidOperationException)
        {
            // 非模态窗口设置 DialogResult 会抛 InvalidOperationException；DB 写入已完成，忽略。
        }
    }

    private static void WaitDialog(UiAutoDialogCloser closer, string expected, int timeoutMs = 10000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            if (closer.Texts.Any(t => t.Contains(expected))) return;
            System.Threading.Thread.Sleep(50);
        }
        Assert.Fail($"未等到弹窗「{expected}」；已见：{string.Join(" / ", closer.Texts)}");
    }

    private static void CleanupLeftovers()
    {
        try
        {
            using var db = new SageLightDbContext();
            var custIds = db.CustOrganizations.Where(c => c.Name.StartsWith(Prefix))
                .Select(c => c.CustId).ToList();
            db.CustConnectionPeople.RemoveRange(db.CustConnectionPeople
                .Where(c => custIds.Contains(c.CustId)));
            db.CustOrganizations.RemoveRange(db.CustOrganizations.Where(c => custIds.Contains(c.CustId)));
            db.CustChannels.RemoveRange(db.CustChannels.Where(c => c.Name.StartsWith(Prefix)));
            db.SaveChanges();
        }
        catch { /* 清理失败不影响用例 */ }
    }

    public void Dispose() => CleanupLeftovers();
}
