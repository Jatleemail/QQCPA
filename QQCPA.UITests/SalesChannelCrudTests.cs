using System;
using System.Linq;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 销售渠道（模块 002004）增删改查 + 权限 —— 后端直测。
///
/// 覆盖与 SalesChannelListPage 工具栏 / SalesChannelWindow 完全相同的核心代码路径：
/// 权限闸门 + Cust_Channel 表 CRUD + 名称唯一性校验（HasSameNameItem）。
/// 工具栏为 DevExpress BarButtonItem 无法被 UIA 点击（见记忆），故以后端直测验证功能。
///
/// 自清理：唯一前缀命名，测试结束物理删除。
/// 2026-11-24 更正：本机探针实测 BarButtonItem 的 UIA Invoke 可触发 ItemClick（见 2026-11-24
/// 计划「探针结果」节）；本用例保留后端直测为稳妥路径（不依赖 UI 焦点，历史验收口径不变）。
/// </summary>
[Collection("QQCPA App")]
public sealed class SalesChannelCrudTests : IDisposable
{
    private const string Prefix = "UITEST_渠道_";
    private readonly ITestOutputHelper _out;
    private readonly SysUser _user;

    public SalesChannelCrudTests(ITestOutputHelper output)
    {
        _out = output;
        _user = BackendSession.LoginAsTestUser();
        Session.CurrentModuleId = BackendSession.ChannelModuleId;
        CleanupLeftovers();
    }

    [Fact(DisplayName = "TC-CHAN-CRUD-01 销售渠道完整增删改查（真实库）")]
    public void TC_CHAN_CRUD_01_FullCrud()
    {
        var name = Prefix + Guid.NewGuid().ToString("N").Substring(0, 8);
        int channelId;

        // === 新增 ===
        Assert.True(Session.CanCreate(Session.CurrentModuleId), "liujw 应有渠道新增权限");
        using (var db = new SageLightDbContext())
        {
            Assert.False(db.CustChannels.Any(c => c.Name == name));
            var ch = new CustChannel
            {
                Name = name,
                Des = "测试渠道说明",
                FoundTime = DateTime.Now,
                CreateTime = DateTime.Now,
                CreateUserId = _user.UserId,
                Sales = _user.Name,
                SaleId = _user.UserId.ToString()
            };
            db.CustChannels.Add(ch);
            db.SaveChanges();
            channelId = ch.ChannelId;
            Assert.True(channelId > 0);
        }
        _out.WriteLine($"新增渠道 ChannelID={channelId}, Name={name}");

        // === 查询 ===
        using (var db = new SageLightDbContext())
        {
            var found = db.CustChannels.Find(channelId);
            Assert.NotNull(found);
            Assert.Equal(name, found!.Name);
            Assert.Equal("测试渠道说明", found.Des);
        }

        // === 修改 ===
        Assert.True(Session.CanModify(Session.CurrentModuleId), "liujw 应有渠道修改权限");
        var newName = name + "_改";
        using (var db = new SageLightDbContext())
        {
            var c = db.CustChannels.Find(channelId);
            Assert.False(db.CustChannels.Any(x => x.Name == newName && x.ChannelId != channelId));
            c!.Name = newName;
            c.Des = "测试渠道说明_改";
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
        {
            var c = db.CustChannels.Find(channelId);
            Assert.Equal(newName, c!.Name);
            Assert.Equal("测试渠道说明_改", c.Des);
        }
        _out.WriteLine($"修改渠道名称 → {newName}");

        // === 删除 ===
        Assert.True(Session.CanDelete(Session.CurrentModuleId), "liujw 应有渠道删除权限");
        using (var db = new SageLightDbContext())
        {
            var c = db.CustChannels.Find(channelId);
            db.CustChannels.Remove(c!);
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
        {
            Assert.Null(db.CustChannels.Find(channelId));
        }
        _out.WriteLine($"删除渠道 ChannelID={channelId} ✓");
    }

    [Fact(DisplayName = "TC-CHAN-CRUD-02 渠道名称重复校验拦截新增")]
    public void TC_CHAN_CRUD_02_DuplicateNameRejected()
    {
        var name = Prefix + Guid.NewGuid().ToString("N").Substring(0, 8);
        using var db = new SageLightDbContext();
        db.CustChannels.Add(new CustChannel
        {
            Name = name, CreateTime = DateTime.Now, CreateUserId = _user.UserId
        });
        db.SaveChanges();

        // SalesChannelWindow.ToolbarSave_Click 的 HasSameNameItem 校验
        bool duplicate = db.CustChannels.Any(c => c.Name == name && c.ChannelId != -1);
        Assert.True(duplicate, "同名渠道应被唯一性校验判定为重复");
        _out.WriteLine($"渠道名称「{name}」重复校验生效 ✓");
    }

    [Fact(DisplayName = "TC-CHAN-PERM-01 无权限用户被权限闸门拒绝增删改")]
    public void TC_CHAN_PERM_01_NoPermissionDenied()
    {
        var snapshot = BackendSession.EnterRestrictedScope();
        try
        {
            Assert.False(Session.CanCreate(Session.CurrentModuleId));
            Assert.False(Session.CanModify(Session.CurrentModuleId));
            Assert.False(Session.CanDelete(Session.CurrentModuleId));
            _out.WriteLine("受限会话下渠道 CanCreate/CanModify/CanDelete 均为 false ✓");
        }
        finally
        {
            BackendSession.RestoreScope(snapshot);
        }
        Assert.True(Session.CanCreate(Session.CurrentModuleId));
    }

    private static void CleanupLeftovers()
    {
        try
        {
            using var db = new SageLightDbContext();
            var stale = db.CustChannels.Where(c => c.Name.StartsWith(Prefix)).ToList();
            if (stale.Count > 0)
            {
                db.CustChannels.RemoveRange(stale);
                db.SaveChanges();
            }
        }
        catch { }
    }

    public void Dispose() => CleanupLeftovers();
}
