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
public sealed class RealPayableImportTests
{
    public RealPayableImportTests() => TestConfigBootstrap.Ensure();

    [Fact(DisplayName = "TC-RP-IMP-02 同文件已保留金额会扣减应付余额")]
    public void ValidateProjectPayable_WithPendingAllocation_BlocksOverAllocation()
    {
        var project = RealPayableImportTestData.PickProjects(1)[0];
        using var db = new SageLightDbContext();
        var pending = new Dictionary<int, decimal>
        {
            [project.ProjectId] = project.Remaining / 2m
        };

        var error = RealPayableSplitService.ValidateProjectPayable(
            new[] { new RealPayableSplitService.SplitEntry(
                project.ContractId, project.ProjectId, project.Remaining) },
            realPayableId: 0,
            db: db,
            pendingByProject: pending);

        Assert.NotNull(error);
        Assert.Contains("超过项目应付余额", error);
    }

    [Fact(DisplayName = "TC-RP-IMP-03 模板包含五个 sheet 与表头")]
    public void CreateTemplate_WritesFiveSheetsWithHeaders()
    {
        var path = Path.Combine(Path.GetTempPath(), $"rp-template-{Guid.NewGuid():N}.xlsx");
        try
        {
            RealPayableImportService.CreateTemplate(path);
            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
            using var pkg = new ExcelPackage(new FileInfo(path));
            Assert.Equal(
                new[] { "实付信息", "已付信息", "项目参考", "机构账户参考", "付款方式类型参考" },
                pkg.Workbook.Worksheets.Select(s => s.Name).ToArray());

            var master = pkg.Workbook.Worksheets["实付信息"];
            Assert.Equal("实付单标识", master.Cells[1, 1].Text);
            Assert.Equal("实付金额", master.Cells[1, 3].Text);
            Assert.Contains("A001", master.Cells[2, 1].Text);

            var detail = pkg.Workbook.Worksheets["已付信息"];
            Assert.Equal("项目ID（勿修改）", detail.Cells[1, 2].Text);
            Assert.Equal("付款类型ID", detail.Cells[1, 4].Text);

            Assert.True(pkg.Workbook.Worksheets["项目参考"].Dimension.End.Row >= 1);
            Assert.True(pkg.Workbook.Worksheets["机构账户参考"].Dimension.End.Row >= 1);
            Assert.True(pkg.Workbook.Worksheets["付款方式类型参考"].Dimension.End.Row >= 1);
        }
        finally { File.Delete(path); }
    }

    private const string DefaultTitle = "UITEST_实付导入_测试";

    private static string WriteValidWorkbook(RealPayableImportTestData.ProjectFixture project,
        string identifier = "A001", decimal amount = 10m, string title = DefaultTitle,
        short? payWay = null, byte? institutionId = null, int? accountId = null,
        short? payType = null, string? masterIdentifier = null)
    {
        return RealPayableImportTestData.WriteWorkbook(pkg =>
        {
            var real = RealPayableImportTestData.AddSheet(pkg, "实付信息",
                "实付单标识", "实付内容", "实付金额", "付款日期", "付款方式ID",
                "付款机构ID", "付款账户ID", "流水号", "收款对象", "说明");
            RealPayableImportTestData.AddRow(real, 2, identifier, title, amount,
                DateTime.Today, payWay, institutionId, accountId, null, null, null);

            var detail = RealPayableImportTestData.AddSheet(pkg, "已付信息",
                "实付单标识", "项目ID（勿修改）", "金额", "付款类型ID",
                "已付内容", "说明", "项目编号", "项目名称", "合同名称");
            RealPayableImportTestData.AddRow(detail, 2, masterIdentifier ?? identifier,
                project.ProjectId, amount, payType, null, null,
                project.ProjectNumber, project.Name, "");
        });
    }

    [Fact(DisplayName = "TC-RP-IMP-04 正常文件解析为可导入分组")]
    public void Parse_ValidFile_ReturnsImportableGroup()
    {
        var project = RealPayableImportTestData.PickProjects(1)[0];
        var path = WriteValidWorkbook(project);
        try
        {
            var preview = RealPayableImportService.ParseAndValidate(path);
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

    [Fact(DisplayName = "TC-RP-IMP-05 缺少工作表抛格式错误")]
    public void Parse_MissingSheet_Throws()
    {
        var path = RealPayableImportTestData.WriteWorkbook(pkg =>
            RealPayableImportTestData.AddSheet(pkg, "实付信息",
                "实付单标识", "实付内容", "实付金额"));
        try
        {
            Assert.Throws<InvalidDataException>(() =>
                RealPayableImportService.ParseAndValidate(path));
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RP-IMP-06 缺少必需列抛格式错误")]
    public void Parse_MissingRequiredColumn_Throws()
    {
        var path = RealPayableImportTestData.WriteWorkbook(pkg =>
        {
            RealPayableImportTestData.AddSheet(pkg, "实付信息", "实付单标识", "实付内容");
            RealPayableImportTestData.AddSheet(pkg, "已付信息",
                "实付单标识", "项目ID（勿修改）", "金额");
        });
        try
        {
            var ex = Assert.Throws<InvalidDataException>(() =>
                RealPayableImportService.ParseAndValidate(path));
            Assert.Contains("实付金额", ex.Message);
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RP-IMP-07 空行跳过、空标识记文件级问题")]
    public void Parse_BlankRowsAndBlankIdentifier()
    {
        var project = RealPayableImportTestData.PickProjects(1)[0];
        var path = RealPayableImportTestData.WriteWorkbook(pkg =>
        {
            var real = RealPayableImportTestData.AddSheet(pkg, "实付信息",
                "实付单标识", "实付内容", "实付金额");
            RealPayableImportTestData.AddRow(real, 2, "A001", "有效", 10m);
            RealPayableImportTestData.AddRow(real, 3, null, null, null);
            RealPayableImportTestData.AddRow(real, 4, "", "空标识", 10m);

            var detail = RealPayableImportTestData.AddSheet(pkg, "已付信息",
                "实付单标识", "项目ID（勿修改）", "金额");
            RealPayableImportTestData.AddRow(detail, 2, "A001", project.ProjectId, 10m);
        });
        try
        {
            var preview = RealPayableImportService.ParseAndValidate(path);
            Assert.Equal(1, preview.ImportableCount);
            Assert.Contains(preview.FileErrors, e => e.Contains("第 4 行"));
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RP-IMP-26 明细 sheet 标识为空记文件级问题")]
    public void Parse_DetailBlankIdentifier_AddsFileError()
    {
        var project = RealPayableImportTestData.PickProjects(1)[0];
        var path = RealPayableImportTestData.WriteWorkbook(pkg =>
        {
            var real = RealPayableImportTestData.AddSheet(pkg, "实付信息",
                "实付单标识", "实付内容", "实付金额");
            RealPayableImportTestData.AddRow(real, 2, "A001", "有效", 10m);

            var detail = RealPayableImportTestData.AddSheet(pkg, "已付信息",
                "实付单标识", "项目ID（勿修改）", "金额");
            RealPayableImportTestData.AddRow(detail, 2, "A001", project.ProjectId, 10m);
            RealPayableImportTestData.AddRow(detail, 3, "", project.ProjectId, 10m);
        });
        try
        {
            var preview = RealPayableImportService.ParseAndValidate(path);
            Assert.Equal(1, preview.ImportableCount);
            Assert.Contains(preview.FileErrors,
                e => e.Contains("已付信息") && e.Contains("第 3 行"));
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RP-IMP-08 标识重复整组失败")]
    public void Parse_DuplicateIdentifier_FailsGroup()
    {
        var project = RealPayableImportTestData.PickProjects(1)[0];
        var path = RealPayableImportTestData.WriteWorkbook(pkg =>
        {
            var real = RealPayableImportTestData.AddSheet(pkg, "实付信息",
                "实付单标识", "实付内容", "实付金额");
            RealPayableImportTestData.AddRow(real, 2, "A001", "第一条", 10m);
            RealPayableImportTestData.AddRow(real, 3, "A001", "第二条", 10m);

            var detail = RealPayableImportTestData.AddSheet(pkg, "已付信息",
                "实付单标识", "项目ID（勿修改）", "金额");
            RealPayableImportTestData.AddRow(detail, 2, "A001", project.ProjectId, 10m);
        });
        try
        {
            var preview = RealPayableImportService.ParseAndValidate(path);
            var group = preview.Groups.Single();
            Assert.False(group.CanImport);
            Assert.Contains("重复", group.Message);
            Assert.Contains("第 2、3 行", group.Message);
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RP-IMP-09 孤儿明细形成失败组")]
    public void Parse_OrphanDetail_FailsGroup()
    {
        var project = RealPayableImportTestData.PickProjects(1)[0];
        var path = RealPayableImportTestData.WriteWorkbook(pkg =>
        {
            var real = RealPayableImportTestData.AddSheet(pkg, "实付信息",
                "实付单标识", "实付内容", "实付金额");
            RealPayableImportTestData.AddRow(real, 2, "A001", "有效", 10m);

            var detail = RealPayableImportTestData.AddSheet(pkg, "已付信息",
                "实付单标识", "项目ID（勿修改）", "金额");
            RealPayableImportTestData.AddRow(detail, 2, "A001", project.ProjectId, 10m);
            RealPayableImportTestData.AddRow(detail, 3, "B001", project.ProjectId, 10m);
        });
        try
        {
            var preview = RealPayableImportService.ParseAndValidate(path);
            Assert.Equal(1, preview.ImportableCount);
            var orphan = preview.Groups.Single(g => g.Identifier == "B001");
            Assert.False(orphan.CanImport);
            Assert.Contains("不存在", orphan.Message);
            Assert.Contains("第 3 行", orphan.Message);
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RP-IMP-10 金额/日期非法整组失败")]
    public void Parse_BadMoneyAndDate_FailsGroup()
    {
        var project = RealPayableImportTestData.PickProjects(1)[0];
        var path = RealPayableImportTestData.WriteWorkbook(pkg =>
        {
            var real = RealPayableImportTestData.AddSheet(pkg, "实付信息",
                "实付单标识", "实付内容", "实付金额", "付款日期");
            RealPayableImportTestData.AddRow(real, 2, "A001", "坏值", "abc", "not-a-date");

            var detail = RealPayableImportTestData.AddSheet(pkg, "已付信息",
                "实付单标识", "项目ID（勿修改）", "金额");
            RealPayableImportTestData.AddRow(detail, 2, "A001", project.ProjectId, 10m);
        });
        try
        {
            var preview = RealPayableImportService.ParseAndValidate(path);
            var group = preview.Groups.Single();
            Assert.False(group.CanImport);
            Assert.Contains("实付金额", group.Message);
            Assert.Contains("付款日期", group.Message);
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RP-IMP-11 主表无明细整组失败")]
    public void Parse_MasterWithoutDetails_FailsGroup()
    {
        var path = RealPayableImportTestData.WriteWorkbook(pkg =>
        {
            var real = RealPayableImportTestData.AddSheet(pkg, "实付信息",
                "实付单标识", "实付内容", "实付金额");
            RealPayableImportTestData.AddRow(real, 2, "A001", "无明细", 10m);
            RealPayableImportTestData.AddSheet(pkg, "已付信息",
                "实付单标识", "项目ID（勿修改）", "金额");
        });
        try
        {
            var preview = RealPayableImportService.ParseAndValidate(path);
            var group = preview.Groups.Single();
            Assert.False(group.CanImport);
            Assert.Contains("未拆分", group.Message);
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RP-IMP-12 明细合计不等于实付金额整组失败")]
    public void Parse_SumMismatch_FailsGroup()
    {
        var project = RealPayableImportTestData.PickProjects(1)[0];
        var path = RealPayableImportTestData.WriteWorkbook(pkg =>
        {
            var real = RealPayableImportTestData.AddSheet(pkg, "实付信息",
                "实付单标识", "实付内容", "实付金额");
            RealPayableImportTestData.AddRow(real, 2, "A001", "合计不符", 100m);

            var detail = RealPayableImportTestData.AddSheet(pkg, "已付信息",
                "实付单标识", "项目ID（勿修改）", "金额");
            RealPayableImportTestData.AddRow(detail, 2, "A001", project.ProjectId, 90m);
        });
        try
        {
            var preview = RealPayableImportService.ParseAndValidate(path);
            var group = preview.Groups.Single();
            Assert.False(group.CanImport);
            Assert.Contains("不等于实付金额", group.Message);
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RP-IMP-13 项目不存在整组失败")]
    public void Parse_UnknownProject_FailsGroup()
    {
        var path = RealPayableImportTestData.WriteWorkbook(pkg =>
        {
            var real = RealPayableImportTestData.AddSheet(pkg, "实付信息",
                "实付单标识", "实付内容", "实付金额");
            RealPayableImportTestData.AddRow(real, 2, "A001", "坏项目", 10m);

            var detail = RealPayableImportTestData.AddSheet(pkg, "已付信息",
                "实付单标识", "项目ID（勿修改）", "金额");
            RealPayableImportTestData.AddRow(detail, 2, "A001", 999999, 10m);
        });
        try
        {
            var preview = RealPayableImportService.ParseAndValidate(path);
            var group = preview.Groups.Single();
            Assert.False(group.CanImport);
            Assert.Contains("不存在", group.Message);
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RP-IMP-14 项目无合同整组失败")]
    public void Parse_ProjectWithoutContract_FailsGroup()
    {
        var projectId = RealPayableImportTestData.PickProjectWithoutContract();
        var path = RealPayableImportTestData.WriteWorkbook(pkg =>
        {
            var real = RealPayableImportTestData.AddSheet(pkg, "实付信息",
                "实付单标识", "实付内容", "实付金额");
            RealPayableImportTestData.AddRow(real, 2, "A001", "无合同", 10m);

            var detail = RealPayableImportTestData.AddSheet(pkg, "已付信息",
                "实付单标识", "项目ID（勿修改）", "金额");
            RealPayableImportTestData.AddRow(detail, 2, "A001", projectId, 10m);
        });
        try
        {
            var preview = RealPayableImportService.ParseAndValidate(path);
            var group = preview.Groups.Single();
            Assert.False(group.CanImport);
            Assert.Contains("没有关联合同", group.Message);
        }
        finally { File.Delete(path); }
    }

    private static int PickProjectWithoutPayable()
    {
        using var db = new SageLightDbContext();
        return db.ProjBaseInfos
            .Where(p => p.ContractId > 0
                        && !db.ContractPayables.Any(cp => cp.ProjectId == p.ProjectId))
            .Select(p => p.ProjectId)
            .First();
    }

    [Fact(DisplayName = "TC-RP-IMP-15 项目无应付信息整组失败")]
    public void Parse_ProjectWithoutPayable_FailsGroup()
    {
        var projectId = PickProjectWithoutPayable();
        var path = RealPayableImportTestData.WriteWorkbook(pkg =>
        {
            var real = RealPayableImportTestData.AddSheet(pkg, "实付信息",
                "实付单标识", "实付内容", "实付金额");
            RealPayableImportTestData.AddRow(real, 2, "A001", "无应付", 10m);

            var detail = RealPayableImportTestData.AddSheet(pkg, "已付信息",
                "实付单标识", "项目ID（勿修改）", "金额");
            RealPayableImportTestData.AddRow(detail, 2, "A001", projectId, 10m);
        });
        try
        {
            var preview = RealPayableImportService.ParseAndValidate(path);
            var group = preview.Groups.Single();
            Assert.False(group.CanImport);
            Assert.Contains("暂无应付信息", group.Message);
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RP-IMP-16 项目应付超限整组失败")]
    public void Parse_PayableExceeded_FailsGroup()
    {
        var project = RealPayableImportTestData.PickProjects(1)[0];
        var amount = project.Remaining + 1m;
        var path = WriteValidWorkbook(project, amount: amount);
        try
        {
            var preview = RealPayableImportService.ParseAndValidate(path);
            var group = preview.Groups.Single();
            Assert.False(group.CanImport);
            Assert.Contains("超过项目应付余额", group.Message);
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RP-IMP-17 同文件两组占用同一项目时第二组失败")]
    public void Parse_SameFileCumulativeAllocation_SecondGroupFails()
    {
        var project = RealPayableImportTestData.PickProjects(1)[0];
        var firstAmount = project.Remaining - 0.5m;
        Assert.True(firstAmount > 0);
        var path = RealPayableImportTestData.WriteWorkbook(pkg =>
        {
            var real = RealPayableImportTestData.AddSheet(pkg, "实付信息",
                "实付单标识", "实付内容", "实付金额");
            RealPayableImportTestData.AddRow(real, 2, "A001", "第一组", firstAmount);
            RealPayableImportTestData.AddRow(real, 3, "A002", "第二组", 1m);

            var detail = RealPayableImportTestData.AddSheet(pkg, "已付信息",
                "实付单标识", "项目ID（勿修改）", "金额");
            RealPayableImportTestData.AddRow(detail, 2, "A001", project.ProjectId, firstAmount);
            RealPayableImportTestData.AddRow(detail, 3, "A002", project.ProjectId, 1m);
        });
        try
        {
            var preview = RealPayableImportService.ParseAndValidate(path);
            Assert.True(preview.Groups.Single(g => g.Identifier == "A001").CanImport);
            var second = preview.Groups.Single(g => g.Identifier == "A002");
            Assert.False(second.CanImport);
            Assert.Contains("超过项目应付余额", second.Message);
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RP-IMP-18 机构/账户/付款方式/付款类型不存在整组失败")]
    public void Parse_InvalidInstitutionAccountAndDictionaries_FailGroup()
    {
        var project = RealPayableImportTestData.PickProjects(1)[0];
        var path = RealPayableImportTestData.WriteWorkbook(pkg =>
        {
            var real = RealPayableImportTestData.AddSheet(pkg, "实付信息",
                "实付单标识", "实付内容", "实付金额", "付款方式ID", "付款机构ID", "付款账户ID");
            RealPayableImportTestData.AddRow(real, 2, "A001", "坏字典", 10m, 32767, 250, 999999);

            var detail = RealPayableImportTestData.AddSheet(pkg, "已付信息",
                "实付单标识", "项目ID（勿修改）", "金额", "付款类型ID");
            RealPayableImportTestData.AddRow(detail, 2, "A001", project.ProjectId, 10m, 32767);
        });
        try
        {
            var preview = RealPayableImportService.ParseAndValidate(path);
            var group = preview.Groups.Single();
            Assert.False(group.CanImport);
            Assert.Contains("付款机构ID", group.Message);
            Assert.Contains("付款账户ID", group.Message);
            Assert.Contains("付款方式ID", group.Message);
            Assert.Contains("付款类型ID", group.Message);
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RP-IMP-19 有效机构/账户/字典可通过")]
    public void Parse_ValidInstitutionAccountAndDictionaries_Pass()
    {
        var project = RealPayableImportTestData.PickProjects(1)[0];
        var (institutionId, accountId) = RealPayableImportTestData.PickInstitutionAndAccount();
        var (payWayId, payTypeId) = RealPayableImportTestData.PickDictionaries();
        var path = RealPayableImportTestData.WriteWorkbook(pkg =>
        {
            var real = RealPayableImportTestData.AddSheet(pkg, "实付信息",
                "实付单标识", "实付内容", "实付金额", "付款方式ID", "付款机构ID", "付款账户ID");
            RealPayableImportTestData.AddRow(real, 2, "A001", "有效字典", 10m,
                payWayId, institutionId, accountId);

            var detail = RealPayableImportTestData.AddSheet(pkg, "已付信息",
                "实付单标识", "项目ID（勿修改）", "金额", "付款类型ID");
            RealPayableImportTestData.AddRow(detail, 2, "A001", project.ProjectId, 10m, payTypeId);
        });
        try
        {
            var preview = RealPayableImportService.ParseAndValidate(path);
            Assert.Equal(1, preview.ImportableCount);
            var group = preview.Groups.Single();
            Assert.Equal(payWayId, group.RealPayableWay);
            Assert.Equal(institutionId, group.InstitutionId);
            Assert.Equal(accountId, group.AccountId);
            Assert.Equal(payTypeId, group.Details.Single().HasPayableType);
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RP-IMP-24 实付单标识超过 50 字符整组失败")]
    public void Parse_IdentifierTooLong_FailsGroup()
    {
        var project = RealPayableImportTestData.PickProjects(1)[0];
        var longId = new string('A', 51);
        var path = RealPayableImportTestData.WriteWorkbook(pkg =>
        {
            var real = RealPayableImportTestData.AddSheet(pkg, "实付信息",
                "实付单标识", "实付内容", "实付金额");
            RealPayableImportTestData.AddRow(real, 2, longId, "长标识", 10m);

            var detail = RealPayableImportTestData.AddSheet(pkg, "已付信息",
                "实付单标识", "项目ID（勿修改）", "金额");
            RealPayableImportTestData.AddRow(detail, 2, longId, project.ProjectId, 10m);
        });
        try
        {
            var preview = RealPayableImportService.ParseAndValidate(path);
            var group = preview.Groups.Single();
            Assert.False(group.CanImport);
            Assert.Contains("50", group.Message);
        }
        finally { File.Delete(path); }
    }

    [Fact(DisplayName = "TC-RP-IMP-27 实付内容超过 100 字符整组失败")]
    public void Parse_TitleTooLong_FailsGroup()
    {
        var project = RealPayableImportTestData.PickProjects(1)[0];
        var path = WriteValidWorkbook(project, title: new string('长', 101));
        try
        {
            var preview = RealPayableImportService.ParseAndValidate(path);
            var group = preview.Groups.Single();
            Assert.False(group.CanImport);
            Assert.Contains("100", group.Message);
        }
        finally { File.Delete(path); }
    }

    private const string ImportTitlePrefix = "UITEST_实付导入_";

    [Fact(DisplayName = "TC-RP-IMP-20 提交写入主表与明细并生成已付编号")]
    public void Commit_WritesMasterAndDetails()
    {
        var project = RealPayableImportTestData.PickProjects(1)[0];
        var title = ImportTitlePrefix + Guid.NewGuid().ToString("N")[..8];
        var (institutionId, accountId) = RealPayableImportTestData.PickInstitutionAndAccount();
        var (payWayId, payTypeId) = RealPayableImportTestData.PickDictionaries();
        var path = WriteValidWorkbook(project, amount: 10m, title: title,
            payWay: payWayId, institutionId: institutionId, accountId: accountId,
            payType: payTypeId);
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

            var preview = RealPayableImportService.ParseAndValidate(path);
            var result = RealPayableImportService.Commit(preview, userId: 1);

            var row = result.Rows.Single();
            Assert.True(row.IsSuccess);
            Assert.NotNull(row.RealPayableId);

            using var db = new SageLightDbContext();
            var master = db.FinaRealPayables.AsNoTracking()
                .Single(p => p.RealPayableId == row.RealPayableId!.Value);
            Assert.Equal(title, master.Title);
            Assert.Equal(10m, master.Amount);
            Assert.Equal(DateTime.Today, master.PayableTime!.Value.Date);
            Assert.Equal(payWayId, master.RealPayableWay);
            Assert.Equal(institutionId, master.InstitutionId);
            Assert.Equal(accountId, master.AccountId);

            var detail = db.FinaHasPayables.AsNoTracking()
                .Single(h => h.RealPayableId == master.RealPayableId);
            Assert.Equal(project.ProjectId, detail.ProjectId);
            Assert.Equal(project.ContractId, detail.ContractId);
            Assert.Equal(10m, detail.Amount);
            Assert.Equal(10m, detail.BalanceAmount);
            Assert.Equal(payTypeId, detail.HasPayableType);
            Assert.Equal(project.Name, detail.Title);
            Assert.StartsWith("FK", detail.HasPayableNumber);
            Assert.Equal(master.PayableTime, detail.HasPayableDate);

            // 导入应只写一条汇总日志（不是每组一条）。
            var log = db.SysUserLogs.AsNoTracking()
                .Where(l => l.UserLogId > baselineLogId &&
                            l.ModuleName == "付款管理" && l.WorkType == "新增" &&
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
                        l.ModuleName == "付款管理" &&
                        l.WorkContent != null && l.WorkContent.Contains("导入成功")));
                    db.SaveChanges();
                }
                RealPayableImportTestData.CleanupByTitlePrefix(ImportTitlePrefix);
            }
            File.Delete(path);
        }
    }

    [Fact(DisplayName = "TC-RP-IMP-21 部分成功只写入合法组")]
    public void Commit_PartialSuccess_WritesOnlyValidGroup()
    {
        var project = RealPayableImportTestData.PickProjects(1)[0];
        var goodTitle = ImportTitlePrefix + "好_" + Guid.NewGuid().ToString("N")[..6];
        var badTitle = ImportTitlePrefix + "坏_" + Guid.NewGuid().ToString("N")[..6];
        var path = RealPayableImportTestData.WriteWorkbook(pkg =>
        {
            var real = RealPayableImportTestData.AddSheet(pkg, "实付信息",
                "实付单标识", "实付内容", "实付金额");
            RealPayableImportTestData.AddRow(real, 2, "A001", goodTitle, 10m);
            RealPayableImportTestData.AddRow(real, 3, "A002", badTitle, 100m);

            var detail = RealPayableImportTestData.AddSheet(pkg, "已付信息",
                "实付单标识", "项目ID（勿修改）", "金额");
            RealPayableImportTestData.AddRow(detail, 2, "A001", project.ProjectId, 10m);
            RealPayableImportTestData.AddRow(detail, 3, "A002", project.ProjectId, 90m);
        });
        try
        {
            var preview = RealPayableImportService.ParseAndValidate(path);
            var result = RealPayableImportService.Commit(preview, userId: 1);

            Assert.Equal(2, result.Rows.Count);
            Assert.Equal(1, result.Success);
            Assert.Equal(1, result.Fail);
            Assert.False(result.Rows.Single(r => r.Identifier == "A002").IsSuccess);

            using var db = new SageLightDbContext();
            Assert.True(db.FinaRealPayables.AsNoTracking().Any(p => p.Title == goodTitle));
            Assert.False(db.FinaRealPayables.AsNoTracking().Any(p => p.Title == badTitle));
        }
        finally
        {
            File.Delete(path);
            RealPayableImportTestData.CleanupByTitlePrefix(ImportTitlePrefix);
        }
    }

    [Fact(DisplayName = "TC-RP-IMP-22 提交前复校验失败不留下无明细主表")]
    public void Commit_RevalidationFailure_LeavesNoOrphanMaster()
    {
        var project = RealPayableImportTestData.PickProjects(1)[0];
        var title = ImportTitlePrefix + "复校验_" + Guid.NewGuid().ToString("N")[..6];
        var path = WriteValidWorkbook(project, amount: 10m, title: title);
        int? consumedId = null;
        try
        {
            var preview = RealPayableImportService.ParseAndValidate(path);
            Assert.Equal(1, preview.ImportableCount);

            using (var db = new SageLightDbContext())
            {
                var consumed = new QQCPA.Models.FinaHasPayable
                {
                    ProjectId = project.ProjectId,
                    Amount = project.Remaining,
                    BalanceAmount = project.Remaining,
                    Title = ImportTitlePrefix + "占用",
                    CreateTime = DateTime.Now
                };
                db.FinaHasPayables.Add(consumed);
                db.SaveChanges();
                consumedId = consumed.HasPayableId;
            }

            var result = RealPayableImportService.Commit(preview, userId: 1);
            Assert.False(result.Rows.Single().IsSuccess);

            using (var db = new SageLightDbContext())
                Assert.False(db.FinaRealPayables.AsNoTracking().Any(p => p.Title == title));
        }
        finally
        {
            if (consumedId.HasValue)
            {
                using var db = new SageLightDbContext();
                var row = db.FinaHasPayables.Find(consumedId.Value);
                if (row != null)
                {
                    db.FinaHasPayables.Remove(row);
                    db.SaveChanges();
                }
            }
            File.Delete(path);
            RealPayableImportTestData.CleanupByTitlePrefix(ImportTitlePrefix);
        }
    }

    [Fact(DisplayName = "TC-RP-IMP-25 主表已写、明细写失败时整组回滚")]
    public void Commit_DetailWriteFailure_RollsBackWithoutOrphanMaster()
    {
        var project = RealPayableImportTestData.PickProjects(1)[0];
        var title = ImportTitlePrefix + "明细失败_" + Guid.NewGuid().ToString("N")[..6];
        var description = new string('描', 500);
        var preview = new RealPayableImportPreview();
        preview.Groups.Add(new RealPayableImportGroup
        {
            Identifier = "DETAILFAIL",
            Title = title,
            Amount = 10m,
            PayableDate = DateTime.Today,
            DetailCount = 1,
            DetailAmount = 10m,
            Details = new List<RealPayableImportDetail>
            {
                new() { ProjectId = project.ProjectId, Amount = 10m, Description = description }
            },
            CanImport = true
        });

        try
        {
            var result = RealPayableImportService.Commit(preview, userId: 1);
            var row = result.Rows.Single();
            Assert.False(row.IsSuccess);
            Assert.False(string.IsNullOrWhiteSpace(row.Message));

            using var db = new SageLightDbContext();
            Assert.False(db.FinaRealPayables.AsNoTracking().Any(p => p.Title == title));
            Assert.False(db.FinaHasPayables.AsNoTracking()
                .Any(h => h.Description != null && h.Description.StartsWith(description)));
        }
        finally
        {
            RealPayableImportTestData.CleanupByTitlePrefix(ImportTitlePrefix);
        }
    }

    [Fact(DisplayName = "TC-RP-IMP-28 主表写入即失败时回滚且不留下主表")]
    public void Commit_MasterWriteFailure_RollsBackWithoutOrphanMaster()
    {
        var project = RealPayableImportTestData.PickProjects(1)[0];
        var longTitle = ImportTitlePrefix + new string('长', 200);
        var preview = new RealPayableImportPreview();
        preview.Groups.Add(new RealPayableImportGroup
        {
            Identifier = "ROLLBACK",
            Title = longTitle,
            Amount = 10m,
            PayableDate = DateTime.Today,
            DetailCount = 1,
            DetailAmount = 10m,
            Details = new List<RealPayableImportDetail>
            {
                new() { ProjectId = project.ProjectId, Amount = 10m, Description = "rollback" }
            },
            CanImport = true
        });

        try
        {
            var result = RealPayableImportService.Commit(preview, userId: 1);
            var row = result.Rows.Single();
            Assert.False(row.IsSuccess);
            Assert.False(string.IsNullOrWhiteSpace(row.Message));

            using var db = new SageLightDbContext();
            Assert.False(db.FinaRealPayables.AsNoTracking()
                .Any(p => p.Title != null && p.Title.StartsWith(ImportTitlePrefix + "长")));
        }
        finally
        {
            RealPayableImportTestData.CleanupByTitlePrefix(ImportTitlePrefix);
        }
    }

    private sealed class CollectProgress : IProgress<RealPayableImportProgress>
    {
        public List<RealPayableImportProgress> Items { get; } = new();
        public void Report(RealPayableImportProgress value) => Items.Add(value);
    }

    [Fact(DisplayName = "TC-RP-IMP-23 提交进度按可导入组报告")]
    public void Commit_ReportsProgress()
    {
        var project = RealPayableImportTestData.PickProjects(1)[0];
        var title = ImportTitlePrefix + "进度_" + Guid.NewGuid().ToString("N")[..6];
        var path = WriteValidWorkbook(project, amount: 10m, title: title);
        try
        {
            var preview = RealPayableImportService.ParseAndValidate(path);
            var progress = new CollectProgress();
            RealPayableImportService.Commit(preview, userId: 1, progress: progress);

            Assert.Contains(progress.Items, p => p.Total == 1);
            Assert.Equal(1, progress.Items.Last().Done);
        }
        finally
        {
            File.Delete(path);
            RealPayableImportTestData.CleanupByTitlePrefix(ImportTitlePrefix);
        }
    }
}
