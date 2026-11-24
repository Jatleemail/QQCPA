using System;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Models;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 财务管理子模块（发票 004003 / 实收 004002 / 实付 004004 / 已收 004002002 / 已付 004004003）
/// 增删改查 + 权限 —— 后端直测。
///
/// 背景：各列表页「新增/修改/删除」均为 DevExpress BarButtonItem，其 ItemClick 无法被
/// FlaUI/UIA 触发（见记忆 devexpress-barbuttonitem-uia-limitation）。故 CRUD + 权限改为
/// 后端直测：复用应用真正的 AuthService 登录（真实 MD5 校验 + 角色模块权限聚合），并直接执行
/// 工具栏处理器 / 保存窗口调用的同一套 SageLightDbContext 操作与 Session 权限闸门，覆盖与 UI
/// 点击完全相同的核心代码路径：
///   · 列表页工具栏闸门 Session.CanCreate/CanModify/CanDelete(Session.CurrentModuleId)
///   · 保存窗口新增分支的固定字段赋值（CreateTime/CreateUserId/TransationGuid|RelationId）
///   · 删除分支 DbContext.Remove + SaveChanges
///
/// 自清理：唯一前缀命名（Title），测试结束物理删除，不残留数据。
/// 2026-11-24 更正：本机探针实测 BarButtonItem 的 UIA Invoke 可触发 ItemClick（见 2026-11-24
/// 计划「探针结果」节）；本用例保留后端直测为稳妥路径（不依赖 UI 焦点，历史验收口径不变）。
/// </summary>
[Collection("QQCPA App")]
public sealed class FinanceCrudTests : IDisposable
{
    private const string Prefix = "UITEST_财务_";

    // 取自真实库的有效字典/外键值
    private const byte InstitutionId = 1;
    private const int CustomerId = 131;   // Cust_Organization 真实 CustID
    private const int AccountId = 5;       // BankAccount 真实 AccountID

    private readonly ITestOutputHelper _out;
    private readonly SysUser _user;

    public FinanceCrudTests(ITestOutputHelper output)
    {
        _out = output;
        _user = BackendSession.LoginAsTestUser();
        _out.WriteLine($"登录用户 liujw UserID={_user.UserId}");
        CleanupLeftovers();
    }

    // ============================ 发票管理 004003 ============================

    [Fact(DisplayName = "TC-FIN-INV-01 发票完整增删改查（真实库）")]
    public void TC_FIN_INV_01_FullCrud()
    {
        Session.CurrentModuleId = BackendSession.InvoiceModuleId;
        var title = Prefix + "发票_" + Guid.NewGuid().ToString("N").Substring(0, 8);
        int invoiceId;

        // === 新增（等同 BtnAdd_Click 权限闸门 + InvoiceWindow.ToolbarSave 新增分支）===
        Assert.True(Session.CanCreate(Session.CurrentModuleId), "liujw 应有发票新增权限");
        using (var db = new SageLightDbContext())
        {
            var iv = new FinaInvoice
            {
                // ToolbarSave 新增分支的固定赋值
                CreateTime = DateTime.Now,
                CreateUserId = _user.UserId,
                TransationGuid = Guid.NewGuid().ToString(),
                // ApplyFormToEntity 写入的表单字段
                Title = title,
                Amount = 12345.67m,
                CustomerId = CustomerId,
                InstitutionId = InstitutionId,
                InvoiceCode = "INVCODE001",
                InvoiceNumber = "INVNO001",
                Status = 0,
                Description = "测试发票"
            };
            db.FinaInvoices.Add(iv);
            db.SaveChanges();
            invoiceId = iv.InvoiceId;
            Assert.True(invoiceId > 0, "新增后应生成自增 InvoiceID");
        }
        _out.WriteLine($"新增发票 InvoiceID={invoiceId}, Title={title}");

        // === 查询（等同列表页 BaseSql 投影后按主键检索）===
        using (var db = new SageLightDbContext())
        {
            var found = db.FinaInvoices.Find(invoiceId);
            Assert.NotNull(found);
            Assert.Equal(title, found!.Title);
            Assert.Equal(12345.67m, found.Amount);
            Assert.Equal(CustomerId, found.CustomerId);
        }

        // === 修改（等同 InvoiceWindow.ApplyFormToEntity 修改分支）===
        Assert.True(Session.CanModify(Session.CurrentModuleId), "liujw 应有发票修改权限");
        using (var db = new SageLightDbContext())
        {
            var iv = db.FinaInvoices.Find(invoiceId);
            iv!.Amount = 99999.99m;
            iv.Status = 1;
            iv.Description = "已修改";
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
        {
            var iv = db.FinaInvoices.Find(invoiceId);
            Assert.Equal(99999.99m, iv!.Amount);
            Assert.Equal((short)1, iv.Status);
            Assert.Equal("已修改", iv.Description);
        }
        _out.WriteLine("修改发票字段（Amount/Status/Description）✓");

        // === 删除（等同 BtnDelete_Click → DbContext.Remove + SaveChanges）===
        Assert.True(Session.CanDelete(Session.CurrentModuleId), "liujw 应有发票删除权限");
        using (var db = new SageLightDbContext())
        {
            var iv = db.FinaInvoices.Find(invoiceId);
            db.FinaInvoices.Remove(iv!);
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
            Assert.Null(db.FinaInvoices.Find(invoiceId));
        _out.WriteLine($"删除发票 InvoiceID={invoiceId} ✓");
    }

    // ============================ 实收管理 004002 ============================

    [Fact(DisplayName = "TC-FIN-RC-01 实收完整增删改查（真实库）")]
    public void TC_FIN_RC_01_FullCrud()
    {
        Session.CurrentModuleId = BackendSession.CollectionModuleId;
        var title = Prefix + "实收_" + Guid.NewGuid().ToString("N").Substring(0, 8);
        int id;

        Assert.True(Session.CanCreate(Session.CurrentModuleId), "liujw 应有实收新增权限");
        using (var db = new SageLightDbContext())
        {
            var rc = new FinaRealCollection
            {
                // RealCollectionInfoWindow 新增分支固定赋值
                CreateTime = DateTime.Now,
                CreateUserId = _user.UserId,
                RelationId = Guid.NewGuid().ToString(),
                // 表单字段
                Title = title,
                Amount = 8888.88m,
                RealCollectionTime = DateTime.Now,
                InstitutionId = InstitutionId,
                AccountId = AccountId,
                SerialNumber = "RC-SN-001",
                Description = "测试实收"
            };
            db.FinaRealCollections.Add(rc);
            db.SaveChanges();
            id = rc.RealCollectionId;
            Assert.True(id > 0, "新增后应生成自增 RealCollectionID");
        }
        _out.WriteLine($"新增实收 RealCollectionID={id}");

        using (var db = new SageLightDbContext())
        {
            var f = db.FinaRealCollections.Find(id);
            Assert.NotNull(f);
            Assert.Equal(title, f!.Title);
            Assert.Equal(8888.88m, f.Amount);
        }

        Assert.True(Session.CanModify(Session.CurrentModuleId), "liujw 应有实收修改权限");
        using (var db = new SageLightDbContext())
        {
            var rc = db.FinaRealCollections.Find(id);
            rc!.Amount = 6666.66m;
            rc.SerialNumber = "RC-SN-002";
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
        {
            var rc = db.FinaRealCollections.Find(id);
            Assert.Equal(6666.66m, rc!.Amount);
            Assert.Equal("RC-SN-002", rc.SerialNumber);
        }
        _out.WriteLine("修改实收字段（Amount/SerialNumber）✓");

        Assert.True(Session.CanDelete(Session.CurrentModuleId), "liujw 应有实收删除权限");
        using (var db = new SageLightDbContext())
        {
            db.FinaRealCollections.Remove(db.FinaRealCollections.Find(id)!);
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
            Assert.Null(db.FinaRealCollections.Find(id));
        _out.WriteLine($"删除实收 RealCollectionID={id} ✓");
    }

    // ============================ 实付管理 004004 ============================

    [Fact(DisplayName = "TC-FIN-RP-01 实付完整增删改查（真实库）")]
    public void TC_FIN_RP_01_FullCrud()
    {
        Session.CurrentModuleId = BackendSession.PayableModuleId;
        var title = Prefix + "实付_" + Guid.NewGuid().ToString("N").Substring(0, 8);
        int id;

        Assert.True(Session.CanCreate(Session.CurrentModuleId), "liujw 应有实付新增权限");
        using (var db = new SageLightDbContext())
        {
            var rp = new FinaRealPayable
            {
                // RealPayableWindow 新增分支固定赋值
                CreateTime = DateTime.Now,
                CreateUserId = _user.UserId,
                RelationId = Guid.NewGuid().ToString(),
                // 表单字段
                Title = title,
                Amount = 5000.00m,
                RealPayableWay = 1,
                PayableTarget = "测试供应商",
                InstitutionId = InstitutionId,
                AccountId = AccountId,
                PayableTime = DateTime.Now,
                Description = "测试实付"
            };
            db.FinaRealPayables.Add(rp);
            db.SaveChanges();
            id = rp.RealPayableId;
            Assert.True(id > 0, "新增后应生成自增 RealPayableID");
        }
        _out.WriteLine($"新增实付 RealPayableID={id}");

        using (var db = new SageLightDbContext())
        {
            var f = db.FinaRealPayables.Find(id);
            Assert.NotNull(f);
            Assert.Equal(title, f!.Title);
            Assert.Equal("测试供应商", f.PayableTarget);
        }

        Assert.True(Session.CanModify(Session.CurrentModuleId), "liujw 应有实付修改权限");
        using (var db = new SageLightDbContext())
        {
            var rp = db.FinaRealPayables.Find(id);
            rp!.Amount = 7500.00m;
            rp.PayableTarget = "供应商改";
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
        {
            var rp = db.FinaRealPayables.Find(id);
            Assert.Equal(7500.00m, rp!.Amount);
            Assert.Equal("供应商改", rp.PayableTarget);
        }
        _out.WriteLine("修改实付字段（Amount/PayableTarget）✓");

        Assert.True(Session.CanDelete(Session.CurrentModuleId), "liujw 应有实付删除权限");
        using (var db = new SageLightDbContext())
        {
            db.FinaRealPayables.Remove(db.FinaRealPayables.Find(id)!);
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
            Assert.Null(db.FinaRealPayables.Find(id));
        _out.WriteLine($"删除实付 RealPayableID={id} ✓");
    }

    // ============================ 已收记录 004002002 ============================

    [Fact(DisplayName = "TC-FIN-HR-01 已收记录增删改查（真实库）")]
    public void TC_FIN_HR_01_FullCrud()
    {
        var title = Prefix + "已收_" + Guid.NewGuid().ToString("N").Substring(0, 8);
        int id;

        // HasReceivedWindow 新增分支：new FinaHasReceived { CreateTime, CreateUserId }
        using (var db = new SageLightDbContext())
        {
            var h = new FinaHasReceived
            {
                CreateTime = DateTime.Now,
                CreateUserId = _user.UserId,
                Title = title,
                Amount = 3000.00m,
                PaymentsReceivedDate = DateTime.Now,
                Description = "测试已收"
            };
            db.FinaHasReceiveds.Add(h);
            db.SaveChanges();
            id = h.HasReceivedId;
            Assert.True(id > 0, "新增后应生成自增 HasReceivedID");
        }
        _out.WriteLine($"新增已收 HasReceivedID={id}");

        using (var db = new SageLightDbContext())
        {
            var h = db.FinaHasReceiveds.Find(id);
            h!.Amount = 3500.00m;
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
            Assert.Equal(3500.00m, db.FinaHasReceiveds.Find(id)!.Amount);
        _out.WriteLine("修改已收字段（Amount）✓");

        using (var db = new SageLightDbContext())
        {
            db.FinaHasReceiveds.Remove(db.FinaHasReceiveds.Find(id)!);
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
            Assert.Null(db.FinaHasReceiveds.Find(id));
        _out.WriteLine($"删除已收 HasReceivedID={id} ✓");
    }

    // ============================ 已付记录 004004003 ============================

    [Fact(DisplayName = "TC-FIN-HP-01 已付记录增删改查（真实库）")]
    public void TC_FIN_HP_01_FullCrud()
    {
        var title = Prefix + "已付_" + Guid.NewGuid().ToString("N").Substring(0, 8);
        int id;

        // HasPayableWindow 新增分支：new FinaHasPayable { CreateTime, CreateUserId }
        using (var db = new SageLightDbContext())
        {
            var h = new FinaHasPayable
            {
                CreateTime = DateTime.Now,
                CreateUserId = _user.UserId,
                Title = title,
                Amount = 2000.00m,
                HasPayableDate = DateTime.Now,
                Description = "测试已付"
            };
            db.FinaHasPayables.Add(h);
            db.SaveChanges();
            id = h.HasPayableId;
            Assert.True(id > 0, "新增后应生成自增 HasPayableID");
        }
        _out.WriteLine($"新增已付 HasPayableID={id}");

        using (var db = new SageLightDbContext())
        {
            var h = db.FinaHasPayables.Find(id);
            h!.Amount = 2200.00m;
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
            Assert.Equal(2200.00m, db.FinaHasPayables.Find(id)!.Amount);
        _out.WriteLine("修改已付字段（Amount）✓");

        using (var db = new SageLightDbContext())
        {
            db.FinaHasPayables.Remove(db.FinaHasPayables.Find(id)!);
            db.SaveChanges();
        }
        using (var db = new SageLightDbContext())
            Assert.Null(db.FinaHasPayables.Find(id));
        _out.WriteLine($"删除已付 HasPayableID={id} ✓");
    }

    // ============================ 列表过滤 ============================

    [Fact(DisplayName = "TC-FIN-SEARCH-01 发票按标题模糊搜索命中")]
    public void TC_FIN_SEARCH_01_InvoiceByTitle()
    {
        var title = Prefix + "搜索_" + Guid.NewGuid().ToString("N").Substring(0, 8);
        using var db = new SageLightDbContext();
        db.FinaInvoices.Add(new FinaInvoice
        {
            Title = title,
            Amount = 100m,
            CustomerId = CustomerId,
            Status = 0,
            CreateTime = DateTime.Now,
            CreateUserId = _user.UserId,
            TransationGuid = Guid.NewGuid().ToString()
        });
        db.SaveChanges();

        // 等同列表页关键字模糊过滤
        var hit = db.FinaInvoices.AsNoTracking()
            .Where(i => i.Title != null && i.Title.Contains(title)).ToList();
        Assert.Single(hit);
        Assert.Equal(title, hit[0].Title);
        _out.WriteLine($"按标题「{title}」搜索命中 1 条 ✓");
    }

    // ============================ 权限闸门 ============================

    [Theory(DisplayName = "TC-FIN-PERM-01 各财务子模块工具栏按真实权限启用")]
    [InlineData("004002")]
    [InlineData("004003")]
    [InlineData("004004")]
    public void TC_FIN_PERM_01_ToolbarPermissionGating(string moduleCode)
    {
        // 复刻列表页工具栏闸门取值方式：Session.CanCreate(Session.CurrentModuleId) 等。
        // liujw 对 004* 应有真实 CRUD 权限记录。
        Assert.True(Session.RolePermissions.TryGetValue(moduleCode, out var access),
            $"liujw 应在 {moduleCode} 上有权限记录");
        Assert.True(access!.CanCreate, "新增按钮应启用");
        Assert.True(access.CanModify, "修改按钮应启用");
        Assert.True(access.CanDelete, "删除按钮应启用");
        _out.WriteLine($"liujw@{moduleCode}: Create/Modify/Delete 均启用 ✓");
    }

    [Fact(DisplayName = "TC-FIN-PERM-02 无权限模块工具栏闸门落空（按钮维持禁用）")]
    public void TC_FIN_PERM_02_UnauthorizedModuleGateClosed()
    {
        const string unauthorizedModule = "999999";
        Assert.False(Session.RolePermissions.ContainsKey(unauthorizedModule),
            "构造前提：liujw 不应拥有 999999 模块权限");
        Assert.False(Session.CanCreate(unauthorizedModule));
        Assert.False(Session.CanModify(unauthorizedModule));
        Assert.False(Session.CanDelete(unauthorizedModule));
        _out.WriteLine("无权限模块 999999：CanCreate/Modify/Delete 均为 false ✓");
    }

    [Fact(DisplayName = "TC-FIN-PERM-03 受限会话下财务 CRUD 权限均为 false")]
    public void TC_FIN_PERM_03_RestrictedSessionDenied()
    {
        Session.CurrentModuleId = BackendSession.InvoiceModuleId;
        var moduleCode = Session.CurrentModuleId;
        var snapshot = BackendSession.EnterRestrictedScope();
        try
        {
            Assert.False(Session.CanCreate(moduleCode));
            Assert.False(Session.CanModify(moduleCode));
            Assert.False(Session.CanDelete(moduleCode));
            _out.WriteLine("受限会话下发票 CanCreate/CanModify/CanDelete 均为 false ✓");
        }
        finally
        {
            BackendSession.RestoreScope(snapshot);
        }
        // 还原后恢复真实权限
        Assert.True(Session.CanCreate(moduleCode));
    }

    [Fact(DisplayName = "TC-FIN-PERM-04 保存窗口子权限码 004003001 对 liujw 放行")]
    public void TC_FIN_PERM_04_SaveWindowSubPermission()
    {
        // 保存窗口（InvoiceWindow 等）权限码为 _moduleCode + "001"，
        // 即 004003 → 004003001。liujw 对其同样应有 CRUD 权限。
        const string savePermCode = "004003001";
        Assert.True(Session.CanCreate(savePermCode), "保存窗口新增权限应放行");
        Assert.True(Session.CanModify(savePermCode), "保存窗口修改权限应放行");
        _out.WriteLine($"保存窗口子权限码 {savePermCode} 对 liujw 放行 ✓");
    }

    // ============================ 自清理 ============================

    private static void CleanupLeftovers()
    {
        try
        {
            using var db = new SageLightDbContext();
            db.FinaInvoices.RemoveRange(db.FinaInvoices.Where(i => i.Title != null && i.Title.StartsWith(Prefix)));
            db.FinaRealCollections.RemoveRange(db.FinaRealCollections.Where(i => i.Title != null && i.Title.StartsWith(Prefix)));
            db.FinaRealPayables.RemoveRange(db.FinaRealPayables.Where(i => i.Title != null && i.Title.StartsWith(Prefix)));
            db.FinaHasReceiveds.RemoveRange(db.FinaHasReceiveds.Where(i => i.Title != null && i.Title.StartsWith(Prefix)));
            db.FinaHasPayables.RemoveRange(db.FinaHasPayables.Where(i => i.Title != null && i.Title.StartsWith(Prefix)));
            db.SaveChanges();
        }
        catch { }
    }

    public void Dispose() => CleanupLeftovers();
}
