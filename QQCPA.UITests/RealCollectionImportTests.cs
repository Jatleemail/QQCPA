using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using OfficeOpenXml;
using QQCPA.Data;
using QQCPA.Helpers;
using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

[Collection("QQCPA Backend")]
public sealed class RealCollectionImportTests
{
    public RealCollectionImportTests() => TestConfigBootstrap.Ensure();

    [Fact(DisplayName = "TC-RC-IMP-02 同文件已保留金额会扣减应收余额")]
    public void ValidateProjectReceivable_WithPendingAllocation_BlocksOverAllocation()
    {
        var project = RealCollectionImportTestData.PickProjects(1)[0];
        using var db = new SageLightDbContext();
        // 先保留一半，再分配全额：余额仍为正，因此命中「超过应收余额」而非「已收满」。
        var pending = new Dictionary<int, decimal>
        {
            [project.ProjectId] = project.Remaining / 2m
        };

        var error = RealCollectionSplitService.ValidateProjectReceivable(
            new[] { new RealCollectionSplitService.SplitEntry(
                project.ContractId, project.ProjectId, project.Remaining) },
            realCollectionId: 0,
            db: db,
            pendingByProject: pending);

        Assert.NotNull(error);
        Assert.Contains("超过项目应收余额", error);
    }

    [Fact(DisplayName = "TC-RC-IMP-03 模板包含四个 sheet 与表头")]
    public void CreateTemplate_WritesFourSheetsWithHeaders()
    {
        var path = Path.Combine(Path.GetTempPath(), $"rc-template-{Guid.NewGuid():N}.xlsx");
        try
        {
            RealCollectionImportService.CreateTemplate(path);

            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
            using var pkg = new ExcelPackage(new FileInfo(path));
            Assert.Equal(
                new[] { "实收信息", "已收信息", "项目参考", "机构账户参考" },
                pkg.Workbook.Worksheets.Select(s => s.Name).ToArray());

            var real = pkg.Workbook.Worksheets["实收信息"];
            Assert.Equal("实收单标识", real.Cells[1, 1].Text);
            Assert.Equal("实收金额", real.Cells[1, 3].Text);
            Assert.Contains("A001", real.Cells[2, 1].Text);

            var detail = pkg.Workbook.Worksheets["已收信息"];
            Assert.Equal("项目ID（勿修改）", detail.Cells[1, 2].Text);

            Assert.True(pkg.Workbook.Worksheets["项目参考"].Dimension.End.Row >= 1);
            Assert.True(pkg.Workbook.Worksheets["机构账户参考"].Dimension.End.Row >= 1);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static string WriteValidWorkbook(
        RealCollectionImportTestData.ProjectFixture project,
        string identifier = "A001",
        decimal amount = 10m,
        string title = "UITEST_导入_测试",
        string? masterIdentifier = null)
    {
        return RealCollectionImportTestData.WriteWorkbook(pkg =>
        {
            var real = RealCollectionImportTestData.AddSheet(pkg, "实收信息",
                "实收单标识", "实收内容", "实收金额", "收款日期",
                "收款机构ID", "收款账户ID", "流水号", "说明");
            RealCollectionImportTestData.AddRow(real, 2, identifier, title, amount,
                DateTime.Today, null, null, null, null);

            var detail = RealCollectionImportTestData.AddSheet(pkg, "已收信息",
                "实收单标识", "项目ID（勿修改）", "项目编号", "项目名称",
                "合同名称", "金额", "开始时间", "结束时间", "说明");
            RealCollectionImportTestData.AddRow(detail, 2, masterIdentifier ?? identifier,
                project.ProjectId, project.ProjectNumber, project.Name, "", amount, null, null, null);
        });
    }

    [Fact(DisplayName = "TC-RC-IMP-04 正常文件解析为可导入分组")]
    public void Parse_ValidFile_ReturnsImportableGroup()
    {
        var project = RealCollectionImportTestData.PickProjects(1)[0];
        var path = WriteValidWorkbook(project);
        try
        {
            var preview = RealCollectionImportService.ParseAndValidate(path);
            Assert.Empty(preview.FileErrors);
            Assert.Equal(1, preview.ImportableCount);
            var group = preview.Groups.Single();
            Assert.Equal("A001", group.Identifier);
            Assert.Equal(10m, group.Amount);
            Assert.Equal(1, group.DetailCount);
            Assert.Equal(10m, group.DetailAmount);
            Assert.Equal(project.ProjectId, group.Details.Single().ProjectId);
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RC-IMP-05 缺少工作表抛格式错误")]
    public void Parse_MissingSheet_Throws()
    {
        var path = RealCollectionImportTestData.WriteWorkbook(pkg =>
            RealCollectionImportTestData.AddSheet(pkg, "实收信息",
                "实收单标识", "实收内容", "实收金额"));
        try
        {
            Assert.Throws<InvalidDataException>(() =>
                RealCollectionImportService.ParseAndValidate(path));
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RC-IMP-06 缺少必需列抛格式错误")]
    public void Parse_MissingRequiredColumn_Throws()
    {
        var path = RealCollectionImportTestData.WriteWorkbook(pkg =>
        {
            RealCollectionImportTestData.AddSheet(pkg, "实收信息", "实收单标识", "实收内容");
            RealCollectionImportTestData.AddSheet(pkg, "已收信息",
                "实收单标识", "项目ID（勿修改）", "金额");
        });
        try
        {
            var ex = Assert.Throws<InvalidDataException>(() =>
                RealCollectionImportService.ParseAndValidate(path));
            Assert.Contains("实收金额", ex.Message);
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RC-IMP-07 空行跳过、空标识记入文件级问题")]
    public void Parse_BlankRowsAndBlankIdentifier()
    {
        var project = RealCollectionImportTestData.PickProjects(1)[0];
        var path = RealCollectionImportTestData.WriteWorkbook(pkg =>
        {
            var real = RealCollectionImportTestData.AddSheet(pkg, "实收信息",
                "实收单标识", "实收内容", "实收金额");
            RealCollectionImportTestData.AddRow(real, 2, "A001", "有效", 10m);
            RealCollectionImportTestData.AddRow(real, 3, null, null, null);
            RealCollectionImportTestData.AddRow(real, 4, "", "空标识", 10m);

            var detail = RealCollectionImportTestData.AddSheet(pkg, "已收信息",
                "实收单标识", "项目ID（勿修改）", "金额");
            RealCollectionImportTestData.AddRow(detail, 2, "A001", project.ProjectId, 10m);
        });
        try
        {
            var preview = RealCollectionImportService.ParseAndValidate(path);
            Assert.Equal(1, preview.ImportableCount);
            Assert.Contains(preview.FileErrors, e => e.Contains("第 4 行"));
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RC-IMP-08 标识重复整组失败")]
    public void Parse_DuplicateIdentifier_FailsGroup()
    {
        var project = RealCollectionImportTestData.PickProjects(1)[0];
        var path = RealCollectionImportTestData.WriteWorkbook(pkg =>
        {
            var real = RealCollectionImportTestData.AddSheet(pkg, "实收信息",
                "实收单标识", "实收内容", "实收金额");
            RealCollectionImportTestData.AddRow(real, 2, "A001", "第一条", 10m);
            RealCollectionImportTestData.AddRow(real, 3, "A001", "第二条", 10m);

            var detail = RealCollectionImportTestData.AddSheet(pkg, "已收信息",
                "实收单标识", "项目ID（勿修改）", "金额");
            RealCollectionImportTestData.AddRow(detail, 2, "A001", project.ProjectId, 10m);
        });
        try
        {
            var preview = RealCollectionImportService.ParseAndValidate(path);
            var group = preview.Groups.Single();
            Assert.False(group.CanImport);
            Assert.Contains("重复", group.Message);
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RC-IMP-09 孤儿明细形成失败组")]
    public void Parse_OrphanDetail_FailsGroup()
    {
        var project = RealCollectionImportTestData.PickProjects(1)[0];
        var path = RealCollectionImportTestData.WriteWorkbook(pkg =>
        {
            var real = RealCollectionImportTestData.AddSheet(pkg, "实收信息",
                "实收单标识", "实收内容", "实收金额");
            RealCollectionImportTestData.AddRow(real, 2, "A001", "有效", 10m);

            var detail = RealCollectionImportTestData.AddSheet(pkg, "已收信息",
                "实收单标识", "项目ID（勿修改）", "金额");
            RealCollectionImportTestData.AddRow(detail, 2, "A001", project.ProjectId, 10m);
            RealCollectionImportTestData.AddRow(detail, 3, "B001", project.ProjectId, 10m);
        });
        try
        {
            var preview = RealCollectionImportService.ParseAndValidate(path);
            Assert.Equal(1, preview.ImportableCount);
            var orphan = preview.Groups.Single(g => g.Identifier == "B001");
            Assert.False(orphan.CanImport);
            Assert.Contains("不存在", orphan.Message);
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RC-IMP-10 金额/日期非法整组失败")]
    public void Parse_BadMoneyAndDate_FailsGroup()
    {
        var project = RealCollectionImportTestData.PickProjects(1)[0];
        var path = RealCollectionImportTestData.WriteWorkbook(pkg =>
        {
            var real = RealCollectionImportTestData.AddSheet(pkg, "实收信息",
                "实收单标识", "实收内容", "实收金额", "收款日期");
            RealCollectionImportTestData.AddRow(real, 2, "A001", "坏值", "abc", "not-a-date");

            var detail = RealCollectionImportTestData.AddSheet(pkg, "已收信息",
                "实收单标识", "项目ID（勿修改）", "金额");
            RealCollectionImportTestData.AddRow(detail, 2, "A001", project.ProjectId, 10m);
        });
        try
        {
            var preview = RealCollectionImportService.ParseAndValidate(path);
            var group = preview.Groups.Single();
            Assert.False(group.CanImport);
            Assert.Contains("实收金额", group.Message);
            Assert.Contains("收款日期", group.Message);
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RC-IMP-11 主表无明细整组失败")]
    public void Parse_MasterWithoutDetails_FailsGroup()
    {
        var path = RealCollectionImportTestData.WriteWorkbook(pkg =>
        {
            var real = RealCollectionImportTestData.AddSheet(pkg, "实收信息",
                "实收单标识", "实收内容", "实收金额");
            RealCollectionImportTestData.AddRow(real, 2, "A001", "无明细", 10m);
            RealCollectionImportTestData.AddSheet(pkg, "已收信息",
                "实收单标识", "项目ID（勿修改）", "金额");
        });
        try
        {
            var preview = RealCollectionImportService.ParseAndValidate(path);
            var group = preview.Groups.Single();
            Assert.False(group.CanImport);
            Assert.Contains("未拆分", group.Message);
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RC-IMP-12 明细合计不等于实收金额整组失败")]
    public void Parse_SumMismatch_FailsGroup()
    {
        var project = RealCollectionImportTestData.PickProjects(1)[0];
        var path = RealCollectionImportTestData.WriteWorkbook(pkg =>
        {
            var real = RealCollectionImportTestData.AddSheet(pkg, "实收信息",
                "实收单标识", "实收内容", "实收金额");
            RealCollectionImportTestData.AddRow(real, 2, "A001", "合计不符", 100m);

            var detail = RealCollectionImportTestData.AddSheet(pkg, "已收信息",
                "实收单标识", "项目ID（勿修改）", "金额");
            RealCollectionImportTestData.AddRow(detail, 2, "A001", project.ProjectId, 90m);
        });
        try
        {
            var preview = RealCollectionImportService.ParseAndValidate(path);
            var group = preview.Groups.Single();
            Assert.False(group.CanImport);
            Assert.Contains("不等于实收金额", group.Message);
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RC-IMP-13 项目不存在整组失败")]
    public void Parse_UnknownProject_FailsGroup()
    {
        var path = RealCollectionImportTestData.WriteWorkbook(pkg =>
        {
            var real = RealCollectionImportTestData.AddSheet(pkg, "实收信息",
                "实收单标识", "实收内容", "实收金额");
            RealCollectionImportTestData.AddRow(real, 2, "A001", "坏项目", 10m);

            var detail = RealCollectionImportTestData.AddSheet(pkg, "已收信息",
                "实收单标识", "项目ID（勿修改）", "金额");
            RealCollectionImportTestData.AddRow(detail, 2, "A001", 999999, 10m);
        });
        try
        {
            var preview = RealCollectionImportService.ParseAndValidate(path);
            var group = preview.Groups.Single();
            Assert.False(group.CanImport);
            Assert.Contains("不存在", group.Message);
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RC-IMP-14 项目无合同整组失败")]
    public void Parse_ProjectWithoutContract_FailsGroup()
    {
        var projectId = RealCollectionImportTestData.PickProjectWithoutContract();
        var path = RealCollectionImportTestData.WriteWorkbook(pkg =>
        {
            var real = RealCollectionImportTestData.AddSheet(pkg, "实收信息",
                "实收单标识", "实收内容", "实收金额");
            RealCollectionImportTestData.AddRow(real, 2, "A001", "无合同", 10m);

            var detail = RealCollectionImportTestData.AddSheet(pkg, "已收信息",
                "实收单标识", "项目ID（勿修改）", "金额");
            RealCollectionImportTestData.AddRow(detail, 2, "A001", projectId, 10m);
        });
        try
        {
            var preview = RealCollectionImportService.ParseAndValidate(path);
            var group = preview.Groups.Single();
            Assert.False(group.CanImport);
            Assert.Contains("没有关联合同", group.Message);
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RC-IMP-15 财务服务项目缺起止时间整组失败")]
    public void Parse_FinancialServiceMissingPeriod_FailsGroup()
    {
        var project = RealCollectionImportTestData.PickProjects(1, financialService: true)[0];
        var path = WriteValidWorkbook(project);
        try
        {
            var preview = RealCollectionImportService.ParseAndValidate(path);
            var group = preview.Groups.Single();
            Assert.False(group.CanImport);
            Assert.Contains("开始时间和结束时间", group.Message);
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RC-IMP-16 项目应收超限整组失败")]
    public void Parse_ReceivableExceeded_FailsGroup()
    {
        var project = RealCollectionImportTestData.PickProjects(1)[0];
        var amount = project.Remaining + 1m;
        var path = WriteValidWorkbook(project, amount: amount);
        try
        {
            var preview = RealCollectionImportService.ParseAndValidate(path);
            var group = preview.Groups.Single();
            Assert.False(group.CanImport);
            Assert.Contains("超过项目应收余额", group.Message);
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RC-IMP-17 同文件两组占用同一项目时第二组失败")]
    public void Parse_SameFileCumulativeAllocation_SecondGroupFails()
    {
        var project = RealCollectionImportTestData.PickProjects(1)[0];
        // 预留 0.50 元，保证第一组通过、第二组仍有正余额但因 1 元超限而失败。
        var firstAmount = project.Remaining - 0.5m;
        Assert.True(firstAmount > 0);
        var path = RealCollectionImportTestData.WriteWorkbook(pkg =>
        {
            var real = RealCollectionImportTestData.AddSheet(pkg, "实收信息",
                "实收单标识", "实收内容", "实收金额");
            RealCollectionImportTestData.AddRow(real, 2, "A001", "第一组", firstAmount);
            RealCollectionImportTestData.AddRow(real, 3, "A002", "第二组", 1m);

            var detail = RealCollectionImportTestData.AddSheet(pkg, "已收信息",
                "实收单标识", "项目ID（勿修改）", "金额");
            RealCollectionImportTestData.AddRow(detail, 2, "A001", project.ProjectId, firstAmount);
            RealCollectionImportTestData.AddRow(detail, 3, "A002", project.ProjectId, 1m);
        });
        try
        {
            var preview = RealCollectionImportService.ParseAndValidate(path);
            Assert.True(preview.Groups.Single(g => g.Identifier == "A001").CanImport);
            var second = preview.Groups.Single(g => g.Identifier == "A002");
            Assert.False(second.CanImport);
            Assert.Contains("超过项目应收余额", second.Message);
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RC-IMP-18 机构/账户不存在整组失败")]
    public void Parse_InvalidInstitutionAndAccount_FailsGroup()
    {
        var project = RealCollectionImportTestData.PickProjects(1)[0];
        var path = RealCollectionImportTestData.WriteWorkbook(pkg =>
        {
            var real = RealCollectionImportTestData.AddSheet(pkg, "实收信息",
                "实收单标识", "实收内容", "实收金额", "收款机构ID", "收款账户ID");
            RealCollectionImportTestData.AddRow(real, 2, "A001", "坏机构", 10m, 250, 999999);

            var detail = RealCollectionImportTestData.AddSheet(pkg, "已收信息",
                "实收单标识", "项目ID（勿修改）", "金额");
            RealCollectionImportTestData.AddRow(detail, 2, "A001", project.ProjectId, 10m);
        });
        try
        {
            var preview = RealCollectionImportService.ParseAndValidate(path);
            var group = preview.Groups.Single();
            Assert.False(group.CanImport);
            Assert.Contains("收款机构ID", group.Message);
            Assert.Contains("收款账户ID", group.Message);
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RC-IMP-19 有效机构/账户可通过")]
    public void Parse_ValidInstitutionAndAccount_Passes()
    {
        var project = RealCollectionImportTestData.PickProjects(1)[0];
        var (institutionId, accountId) = RealCollectionImportTestData.PickInstitutionAndAccount();
        var path = RealCollectionImportTestData.WriteWorkbook(pkg =>
        {
            var real = RealCollectionImportTestData.AddSheet(pkg, "实收信息",
                "实收单标识", "实收内容", "实收金额", "收款机构ID", "收款账户ID");
            RealCollectionImportTestData.AddRow(real, 2, "A001", "有效机构", 10m,
                institutionId, accountId);

            var detail = RealCollectionImportTestData.AddSheet(pkg, "已收信息",
                "实收单标识", "项目ID（勿修改）", "金额");
            RealCollectionImportTestData.AddRow(detail, 2, "A001", project.ProjectId, 10m);
        });
        try
        {
            var preview = RealCollectionImportService.ParseAndValidate(path);
            Assert.Equal(1, preview.ImportableCount);
            Assert.Equal(institutionId, preview.Groups.Single().InstitutionId);
            Assert.Equal(accountId, preview.Groups.Single().AccountId);
        }
        finally { File.Delete(path); }
    }

    private const string ImportTitlePrefix = "UITEST_导入_";

    [Fact(DisplayName = "TC-RC-IMP-20 提交写入主表与明细并生成已收编号")]
    public void Commit_WritesMasterAndDetails()
    {
        var project = RealCollectionImportTestData.PickProjects(1)[0];
        var title = ImportTitlePrefix + Guid.NewGuid().ToString("N")[..8];
        var path = WriteValidWorkbook(project, amount: 10m, title: title);
        var originalUser = Session.CurrentUser;
        var originalEnabled = UserAuditLogService.Enabled;
        int baselineLogId;
        using (var db = new SageLightDbContext())
            baselineLogId = db.SysUserLogs.AsNoTracking()
                .Select(l => (int?)l.UserLogId).Max() ?? 0;
        try
        {
            var auditUser = BackendSession.LoginAsTestUser();
            Session.CurrentUser = auditUser;
            UserAuditLogService.Enabled = true;

            var preview = RealCollectionImportService.ParseAndValidate(path);
            var result = RealCollectionImportService.Commit(preview, userId: 1);

            var row = result.Rows.Single();
            Assert.True(row.IsSuccess);
            Assert.NotNull(row.RealCollectionId);

            using var db = new SageLightDbContext();
            var master = db.FinaRealCollections.AsNoTracking()
                .Single(r => r.RealCollectionId == row.RealCollectionId!.Value);
            Assert.Equal(title, master.Title);
            Assert.Equal(10m, master.Amount);
            Assert.Equal(DateTime.Today, master.RealCollectionTime!.Value.Date);

            var detail = db.FinaHasReceiveds.AsNoTracking()
                .Single(h => h.RealCollectionId == master.RealCollectionId);
            Assert.Equal(project.ProjectId, detail.ProjectId);
            Assert.Equal(project.ContractId, detail.ContractId);
            Assert.Equal(10m, detail.Amount);
            Assert.Equal(10m, detail.BalanceAmount);
            Assert.Equal(project.Name, detail.Title);
            Assert.StartsWith("SK", detail.HasReceivedNumber);
            Assert.Equal(master.RealCollectionTime, detail.PaymentsReceivedDate);

            // 导入应只写一条汇总日志（不是每组一条）。
            var log = db.SysUserLogs.AsNoTracking()
                .Where(l => l.UserLogId > baselineLogId &&
                            l.ModuleName == "收款管理" && l.WorkType == "新增" &&
                            l.WorkContent != null && l.WorkContent.Contains("导入成功"))
                .OrderByDescending(l => l.UserLogId).FirstOrDefault();
            Assert.NotNull(log);
            Assert.Contains("组", log!.WorkContent);
            Assert.Equal(auditUser.UserId, log.UserId);
        }
        finally
        {
            UserAuditLogService.Enabled = originalEnabled;
            Session.CurrentUser = originalUser;
            using (UserAuditLogService.Suppress())
            {
                using (var db = new SageLightDbContext())
                {
                    db.SysUserLogs.RemoveRange(db.SysUserLogs.Where(l =>
                        l.UserLogId > baselineLogId &&
                        l.ModuleName == "收款管理" &&
                        l.WorkContent != null && l.WorkContent.Contains("导入成功")));
                    db.SaveChanges();
                }
                RealCollectionImportTestData.CleanupByTitlePrefix(ImportTitlePrefix);
            }
            File.Delete(path);
        }
    }

    [Fact(DisplayName = "TC-RC-IMP-21 部分成功只写入合法组")]
    public void Commit_PartialSuccess_WritesOnlyValidGroup()
    {
        var project = RealCollectionImportTestData.PickProjects(1)[0];
        var goodTitle = ImportTitlePrefix + "好_" + Guid.NewGuid().ToString("N")[..6];
        var badTitle = ImportTitlePrefix + "坏_" + Guid.NewGuid().ToString("N")[..6];
        var path = RealCollectionImportTestData.WriteWorkbook(pkg =>
        {
            var real = RealCollectionImportTestData.AddSheet(pkg, "实收信息",
                "实收单标识", "实收内容", "实收金额");
            RealCollectionImportTestData.AddRow(real, 2, "A001", goodTitle, 10m);
            RealCollectionImportTestData.AddRow(real, 3, "A002", badTitle, 100m);

            var detail = RealCollectionImportTestData.AddSheet(pkg, "已收信息",
                "实收单标识", "项目ID（勿修改）", "金额");
            RealCollectionImportTestData.AddRow(detail, 2, "A001", project.ProjectId, 10m);
            RealCollectionImportTestData.AddRow(detail, 3, "A002", project.ProjectId, 90m);
        });
        try
        {
            var preview = RealCollectionImportService.ParseAndValidate(path);
            var result = RealCollectionImportService.Commit(preview, userId: 1);

            Assert.Equal(1, result.Success);
            Assert.Equal(1, result.Fail);

            using var db = new SageLightDbContext();
            Assert.True(db.FinaRealCollections.AsNoTracking().Any(r => r.Title == goodTitle));
            Assert.False(db.FinaRealCollections.AsNoTracking().Any(r => r.Title == badTitle));
        }
        finally
        {
            File.Delete(path);
            RealCollectionImportTestData.CleanupByTitlePrefix(ImportTitlePrefix);
        }
    }

    [Fact(DisplayName = "TC-RC-IMP-22 提交前复校验失败不留下无明细主表")]
    public void Commit_RevalidationFailure_LeavesNoOrphanMaster()
    {
        var project = RealCollectionImportTestData.PickProjects(1)[0];
        var title = ImportTitlePrefix + "复校验_" + Guid.NewGuid().ToString("N")[..6];
        var path = WriteValidWorkbook(project, amount: 10m, title: title);
        int? consumedId = null;
        try
        {
            var preview = RealCollectionImportService.ParseAndValidate(path);
            Assert.Equal(1, preview.ImportableCount);

            // 预览后把项目剩余应收全部占掉，使提交前复校验失败。
            using (var db = new SageLightDbContext())
            {
                var consumed = new QQCPA.Models.FinaHasReceived
                {
                    ProjectId = project.ProjectId,
                    Amount = project.Remaining,
                    BalanceAmount = project.Remaining,
                    Title = ImportTitlePrefix + "占用",
                    CreateTime = DateTime.Now
                };
                db.FinaHasReceiveds.Add(consumed);
                db.SaveChanges();
                consumedId = consumed.HasReceivedId;
            }

            var result = RealCollectionImportService.Commit(preview, userId: 1);
            Assert.False(result.Rows.Single().IsSuccess);

            using (var db = new SageLightDbContext())
                Assert.False(db.FinaRealCollections.AsNoTracking()
                    .Any(r => r.Title == title));
        }
        finally
        {
            if (consumedId.HasValue)
            {
                using var db = new SageLightDbContext();
                var row = db.FinaHasReceiveds.Find(consumedId.Value);
                if (row != null)
                {
                    db.FinaHasReceiveds.Remove(row);
                    db.SaveChanges();
                }
            }
            File.Delete(path);
            RealCollectionImportTestData.CleanupByTitlePrefix(ImportTitlePrefix);
        }
    }

    private sealed class CollectProgress : IProgress<RealCollectionImportProgress>
    {
        public List<RealCollectionImportProgress> Items { get; } = new();
        public void Report(RealCollectionImportProgress value) => Items.Add(value);
    }

    [Fact(DisplayName = "TC-RC-IMP-23 提交进度按可导入组报告")]
    public void Commit_ReportsProgress()
    {
        var project = RealCollectionImportTestData.PickProjects(1)[0];
        var title = ImportTitlePrefix + "进度_" + Guid.NewGuid().ToString("N")[..6];
        var path = WriteValidWorkbook(project, amount: 10m, title: title);
        try
        {
            var preview = RealCollectionImportService.ParseAndValidate(path);
            var progress = new CollectProgress();
            RealCollectionImportService.Commit(preview, userId: 1, progress: progress);

            Assert.Contains(progress.Items, p => p.Total == 1);
            Assert.Equal(1, progress.Items.Last().Done);
        }
        finally
        {
            File.Delete(path);
            RealCollectionImportTestData.CleanupByTitlePrefix(ImportTitlePrefix);
        }
    }

    [Fact(DisplayName = "TC-RC-IMP-24 实收单标识超过 50 字符整组失败")]
    public void Parse_IdentifierTooLong_FailsGroup()
    {
        var project = RealCollectionImportTestData.PickProjects(1)[0];
        var longId = new string('A', 51);
        var path = RealCollectionImportTestData.WriteWorkbook(pkg =>
        {
            var real = RealCollectionImportTestData.AddSheet(pkg, "实收信息",
                "实收单标识", "实收内容", "实收金额");
            RealCollectionImportTestData.AddRow(real, 2, longId, "长标识", 10m);

            var detail = RealCollectionImportTestData.AddSheet(pkg, "已收信息",
                "实收单标识", "项目ID（勿修改）", "金额");
            RealCollectionImportTestData.AddRow(detail, 2, longId, project.ProjectId, 10m);
        });
        try
        {
            var preview = RealCollectionImportService.ParseAndValidate(path);
            var group = preview.Groups.Single();
            Assert.False(group.CanImport);
            Assert.Contains("50", group.Message);
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RC-IMP-25 提交中途失败回滚且不留下主表")]
    public void Commit_MidWriteFailure_RollsBackWithoutOrphanMaster()
    {
        var project = RealCollectionImportTestData.PickProjects(1)[0];
        // 210 chars > Fina_RealCollection.Title NVARCHAR(100)，让主表 SaveChanges 在事务内失败，
        // 从而覆盖「写入中途异常 → 回滚 → 不留下无明细主表」路径。
        var longTitle = ImportTitlePrefix + new string('长', 200);
        var preview = new RealCollectionImportPreview();
        preview.Groups.Add(new RealCollectionImportGroup
        {
            Identifier = "ROLLBACK",
            Title = longTitle,
            Amount = 10m,
            RealCollectionDate = DateTime.Today,
            DetailCount = 1,
            DetailAmount = 10m,
            Details = new List<RealCollectionImportDetail>
            {
                new() { ProjectId = project.ProjectId, Amount = 10m, Description = "rollback" }
            },
            CanImport = true
        });

        try
        {
            var result = RealCollectionImportService.Commit(preview, userId: 1);
            var row = result.Rows.Single();
            Assert.False(row.IsSuccess);
            Assert.False(string.IsNullOrWhiteSpace(row.Message));

            using var db = new SageLightDbContext();
            Assert.False(db.FinaRealCollections.AsNoTracking()
                .Any(r => r.Title != null && r.Title.StartsWith(ImportTitlePrefix + "长")));
        }
        finally
        {
            RealCollectionImportTestData.CleanupByTitlePrefix(ImportTitlePrefix);
        }
    }
}
