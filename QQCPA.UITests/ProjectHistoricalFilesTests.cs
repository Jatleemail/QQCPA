using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

/// <summary>历史文件来源标注映射直测（真实库，写入探针行并清理）。
/// spec 2026-09-16 §5.3：report 匹配优先于 project 匹配，Contains 模糊规则沿用。</summary>
[Collection("QQCPA Backend")]
public class ProjectHistoricalFilesTests
{
    private const int ProbeProjectId = 876543;
    private const int ProbeReportId = 876544;

    public ProjectHistoricalFilesTests()
    {
        TestConfigBootstrap.Ensure();   // testhost 下 ConfigurationManager 读不到被测程序集 .config，注入连接串
    }

    [Fact(DisplayName = "TC-PFHIST-01 report 匹配优先；无关行剔除；报告标注含子编号")]
    public void Load_LabelsAndFilters()
    {
        using var db = new SageLightDbContext();
        var basic = new FileManagement { Name = "pfh-basic.docx",
            FullPath = $@"C:\legacy\{ProbeProjectId}\pfh-basic.docx", CreateTime = new DateTime(2026, 9, 1), CreateUserId = 1 };
        var report = new FileManagement { Name = "pfh-report.pdf",
            FullPath = $@"C:\App\Reports\{ProbeReportId}\pfh-report.pdf", CreateTime = new DateTime(2026, 9, 2), CreateUserId = 1 };
        var other = new FileManagement { Name = "pfh-other.txt",
            FullPath = @"C:\knowledge\service\pfh-other.txt", CreateTime = new DateTime(2026, 9, 3), CreateUserId = 1 };
        db.FileManagements.AddRange(basic, report, other);
        db.SaveChanges();
        try
        {
            var reports = new List<ProjReportInfo>
            {
                new() { ReportId = ProbeReportId, ProjectId = ProbeProjectId, SunReportNumber = "" },
            };
            var list = ProjectHistoricalFiles.Load(db, ProbeProjectId, reports);

            // 只断言本用例的探针行（库里可能有其他真实数据，数字探针 id 不会与之碰撞）
            var ours = list.Where(x => x.Name.StartsWith("pfh-")).ToList();
            Assert.Equal(2, ours.Count);
            Assert.Equal("pfh-report.pdf", ours[0].Name);   // CreateTime 倒序
            Assert.Equal("报告信息·#876544", ours[0].SourceLabel);
            Assert.Equal("pfh-basic.docx", ours[1].Name);
            Assert.Equal("基本信息", ours[1].SourceLabel);
            Assert.DoesNotContain(list, x => x.Name == "pfh-other.txt");
        }
        finally
        {
            db.FileManagements.RemoveRange(basic, report, other);
            db.SaveChanges();
        }
    }

    [Fact(DisplayName = "TC-PFHIST-02 报告有子编号时标注用子编号")]
    public void Load_ReportLabelUsesSubNumber()
    {
        using var db = new SageLightDbContext();
        var row = new FileManagement { Name = "pfh-sub.pdf",
            FullPath = $@"C:\App\Reports\{ProbeReportId}\pfh-sub.pdf", CreateTime = new DateTime(2026, 9, 5), CreateUserId = 1 };
        db.FileManagements.Add(row);
        db.SaveChanges();
        try
        {
            var reports = new List<ProjReportInfo>
            {
                new() { ReportId = ProbeReportId, ProjectId = ProbeProjectId, SunReportNumber = "ZZ-2026-001" },
            };
            var ours = ProjectHistoricalFiles.Load(db, ProbeProjectId, reports)
                .Single(x => x.Name == "pfh-sub.pdf");
            Assert.Equal("报告信息·ZZ-2026-001", ours.SourceLabel);
        }
        finally
        {
            db.FileManagements.Remove(row);
            db.SaveChanges();
        }
    }

    [Fact(DisplayName = "TC-PFHIST-03 上传用户：CreateUserId 取名；无对应用户退化为空串（不显示 id 数字）")]
    public void Load_UploaderNameResolved()
    {
        using var db = new SageLightDbContext();
        // 用库里真实存在的用户，断言才能同时钉住「查到了谁」与「名字原样透出」
        var user = db.SysUsers.AsNoTracking().FirstOrDefault(u => u.Name != null && u.Name != "");
        Assert.NotNull(user);

        var known = new FileManagement { Name = "pfh-who.docx",
            FullPath = $@"C:\legacy\{ProbeProjectId}\pfh-who.docx", CreateTime = new DateTime(2026, 9, 4),
            CreateUserId = user.UserId };
        var orphan = new FileManagement { Name = "pfh-orphan.docx",
            FullPath = $@"C:\legacy\{ProbeProjectId}\pfh-orphan.docx", CreateTime = new DateTime(2026, 9, 4),
            CreateUserId = -1 };
        db.FileManagements.AddRange(known, orphan);
        db.SaveChanges();
        try
        {
            var list = ProjectHistoricalFiles.Load(db, ProbeProjectId, new List<ProjReportInfo>());

            Assert.Equal(user.Name, list.Single(x => x.Name == "pfh-who.docx").UploaderName);
            Assert.Equal("", list.Single(x => x.Name == "pfh-orphan.docx").UploaderName);
        }
        finally
        {
            db.FileManagements.RemoveRange(known, orphan);
            db.SaveChanges();
        }
    }
}
