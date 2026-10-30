using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using QQCPA.Services;
using Xunit;

namespace QQCPA.UITests;

/// <summary>报告/修改文件夹与群聊通知的集成直测（真 FileServer + 真库）。
/// 目录复用迁移落点：历史文件/报告信息 # {ReportID}、历史文件/报告修改 # {SignReportID}。</summary>
[Collection("QQCPA Backend")]
public class ReportFolderServiceTests
{
    private const int ProjectId = 52987;
    private const string Root = @"C:\QQCPA_ProjectFiles";

    [Fact(DisplayName = "TC-RPTFOLDER-01 主报告：建目录且只发一条类型3通知（幂等）")]
    public async Task MainReport_CreatesFolder_AndSingleNotification()
    {
        BackendSession.LoginAsTestUser();
        var report = new ProjReportInfo
        {
            ReportId = 990001,
            ProjectId = ProjectId,
            SunReportNumber = "A测试主报告"
        };
        var relative = ProjectFileLayout.ReportFolder(report.ReportId);
        var physical = Physical(relative);
        Cleanup(relative);
        try
        {
            var svc = new ReportFolderService();
            var first = await svc.EnsureReportFolderAsync(report, notifyIfMain: true);
            var second = await svc.EnsureReportFolderAsync(report, notifyIfMain: true);

            Assert.True(Directory.Exists(physical), "主报告目录未创建");
            Assert.True(first.Notified);
            Assert.False(second.Notified, "重复保存不得写出第二条通知");

            using var db = new SageLightDbContext();
            Assert.Equal(1, db.ProjChatMessages.Count(m =>
                m.GroupId == ProjectId && m.MessageType == 3 && m.FilePath == relative));
        }
        finally { Cleanup(relative); }
    }

    [Fact(DisplayName = "TC-RPTFOLDER-02 非主报告：建目录但不发通知")]
    public async Task SubReport_CreatesFolder_WithoutNotification()
    {
        BackendSession.LoginAsTestUser();
        var report = new ProjReportInfo
        {
            ReportId = 990002,
            ProjectId = ProjectId,
            SunReportNumber = "子报告"
        };
        var relative = ProjectFileLayout.ReportFolder(report.ReportId);
        var physical = Physical(relative);
        Cleanup(relative);
        try
        {
            var result = await new ReportFolderService().EnsureReportFolderAsync(report, notifyIfMain: true);

            Assert.True(Directory.Exists(physical));
            Assert.False(result.Notified);
            using var db = new SageLightDbContext();
            Assert.False(db.ProjChatMessages.Any(m => m.GroupId == ProjectId && m.FilePath == relative));
        }
        finally { Cleanup(relative); }
    }

    [Fact(DisplayName = "TC-RPTFOLDER-03 修改记录：建修改目录并发类型3通知")]
    public async Task Modification_CreatesFolder_AndNotifies()
    {
        BackendSession.LoginAsTestUser();
        var report = new ProjReportInfo
        {
            ReportId = 990003,
            ProjectId = ProjectId,
            SunReportNumber = "主报告"
        };
        var sign = new ProjSignReport { SignReportId = 990004, ReportId = report.ReportId, Title = "补充说明" };
        var relative = ProjectFileLayout.ReportModFolder(sign.SignReportId);
        var physical = Physical(relative);
        Cleanup(relative);
        try
        {
            await new ReportFolderService().EnsureModificationFolderAsync(report, sign);

            Assert.True(Directory.Exists(physical), "修改目录未创建");
            using var db = new SageLightDbContext();
            var msg = db.ProjChatMessages.AsNoTracking().Single(m =>
                m.GroupId == ProjectId && m.MessageType == 3 && m.FilePath == relative);
            Assert.Equal("系统", msg.SenderName);
            Assert.Null(msg.SenderId);
            Assert.Contains("补充说明", msg.MessageContent);
        }
        finally { Cleanup(relative); }
    }

    [Fact(DisplayName = "TC-RPTFOLDER-04 新报告按编号命名建目录并通知")]
    public async Task NewReport_CreatesNumberNamedFolder()
    {
        BackendSession.LoginAsTestUser();
        var report = new ProjReportInfo
        {
            ReportId = 990005,
            ProjectId = ProjectId,
            SunReportNumber = "A测试主报告",
            ReportNumber = "UITEST_编号文件夹0001",
            ReportFolderName = "UITEST_编号文件夹0001"
        };
        var relative = ReportFolderNaming.ReportFolder(report);
        var physical = Physical(relative);
        Cleanup(relative);
        try
        {
            var result = await new ReportFolderService().EnsureReportFolderAsync(report, notifyIfMain: true);

            Assert.True(result.Notified);
            Assert.True(Directory.Exists(physical), "编号命名的报告目录未创建");
            using var db = new SageLightDbContext();
            var msg = db.ProjChatMessages.AsNoTracking().Single(m =>
                m.GroupId == ProjectId && m.MessageType == 3 && m.FilePath == relative);
            Assert.Equal("UITEST_编号文件夹0001", msg.FileName);
            Assert.Equal(relative, msg.FilePath);
        }
        finally { Cleanup(relative); }
    }

    private static string Physical(string relative) =>
        Path.Combine(Root, ProjectId.ToString(), relative.Replace('/', '\\'));

    private static void Cleanup(string relative)
    {
        using var db = new SageLightDbContext();
        var ids = db.ProjChatMessages
            .Where(m => m.GroupId == ProjectId && m.FilePath == relative)
            .Select(m => m.MessageId)
            .ToList();
        if (ids.Count > 0)
            db.ProjMessageReadStatuses
                .Where(r => r.MessageId.HasValue && ids.Contains(r.MessageId.Value))
                .ExecuteDelete();
        db.ProjChatMessages.Where(m => m.GroupId == ProjectId && m.FilePath == relative).ExecuteDelete();
        var physical = Physical(relative);
        try { if (Directory.Exists(physical)) Directory.Delete(physical, true); } catch { }
    }
}
