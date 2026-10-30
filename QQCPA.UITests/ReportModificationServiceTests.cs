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

/// <summary>报告修改记录（Proj_SignReport）的保存/列表/删除直测。
/// 用临时报告行挂载，测试结束清理记录、流程行、通知消息与物理目录。</summary>
[Collection("QQCPA Backend")]
public class ReportModificationServiceTests
{
    private const int ProjectId = 52987;
    private const string FilesRoot = @"C:\QQCPA_ProjectFiles";

    [Fact(DisplayName = "TC-RPTMOD-01 新增修改记录：状态90/GUID/创建人，建目录并通知，列表可读")]
    public async Task Create_WritesRecord_EnsuresFolder_AndLoads()
    {
        var user = BackendSession.LoginAsTestUser();
        var report = CreateTempReport(user.UserId);
        try
        {
            var svc = new ReportModificationService();
            var sign = await svc.CreateAndEnsureFolderAsync(
                report, "补充说明", new DateTime(2026, 10, 21, 9, 0, 0), "审核意见", true);

            Assert.NotEqual(0, sign.SignReportId);
            Assert.Equal("补充说明", sign.Title);
            Assert.Equal((short)90, sign.Status);
            Assert.False(string.IsNullOrWhiteSpace(sign.TransationGuid));
            Assert.Equal(user.UserId, sign.CreateUserId);

            var path = ReportFolderNaming.ModFolder(sign);
            Assert.True(Directory.Exists(Physical(path)), "修改文件夹未创建");
            using (var db = new SageLightDbContext())
            {
                Assert.True(db.ProjChatMessages.AsNoTracking().Any(m =>
                    m.GroupId == ProjectId && m.MessageType == 3 && m.FilePath == path),
                    "修改记录通知未落库");
            }

            var row = Assert.Single(svc.Load(report.ReportId));
            Assert.Equal(sign.SignReportId, row.SignReportId);
            Assert.Equal("补充说明", row.Title);
            Assert.Equal(user.Name, row.CreatorName);
            Assert.Equal("审核意见", row.Opinion);
            Assert.True(row.IsReceiveReport);
            Assert.False(string.IsNullOrWhiteSpace(row.StatusName));
            Assert.Equal("2026-10-21 09:00", row.SignTimeText);
        }
        finally { Cleanup(report.ReportId); }
    }

    [Fact(DisplayName = "TC-RPTMOD-02 更新修改记录：字段生效且不重复发通知")]
    public async Task Update_ChangesFields_WithoutSecondNotification()
    {
        var user = BackendSession.LoginAsTestUser();
        var report = CreateTempReport(user.UserId);
        try
        {
            var svc = new ReportModificationService();
            var sign = await svc.CreateAndEnsureFolderAsync(report, "原原因", null, "原意见", false);
            var path = ReportFolderNaming.ModFolder(sign);
            int before;
            using (var db = new SageLightDbContext())
                before = db.ProjChatMessages.Count(m => m.GroupId == ProjectId && m.FilePath == path);

            svc.Update(sign.SignReportId, "新原因", new DateTime(2026, 10, 22, 10, 30, 0), "新意见", true);

            using (var db = new SageLightDbContext())
                Assert.Equal(before, db.ProjChatMessages.Count(m => m.GroupId == ProjectId && m.FilePath == path));

            var row = Assert.Single(svc.Load(report.ReportId));
            Assert.Equal("新原因", row.Title);
            Assert.Equal("新意见", row.Opinion);
            Assert.True(row.IsReceiveReport);
            Assert.Equal("2026-10-22 10:30", row.SignTimeText);
        }
        finally { Cleanup(report.ReportId); }
    }

    [Fact(DisplayName = "TC-RPTMOD-03 删除修改记录：流程已启动则拒绝，未启动则删除")]
    public async Task Delete_BlocksWhenFlowStarted()
    {
        var user = BackendSession.LoginAsTestUser();
        var report = CreateTempReport(user.UserId);
        try
        {
            var svc = new ReportModificationService();
            var sign = await svc.CreateAndEnsureFolderAsync(report, "待删除", null, null, false);

            using (var db = new SageLightDbContext())
            {
                db.FlowDealTransations.Add(new FlowDealTransation
                {
                    TransationGuid = sign.TransationGuid,
                    CreateTime = DateTime.Now,
                    IsCurrentDeal = true
                });
                db.SaveChanges();
            }

            Assert.False(svc.Delete(sign.SignReportId), "流程已启动仍允许删除");
            using (var db = new SageLightDbContext())
                Assert.True(db.ProjSignReports.AsNoTracking().Any(s => s.SignReportId == sign.SignReportId));

            using (var db = new SageLightDbContext())
            {
                db.FlowDealTransations.Where(t => t.TransationGuid == sign.TransationGuid).ExecuteDelete();
            }

            Assert.True(svc.Delete(sign.SignReportId));
            using (var db = new SageLightDbContext())
                Assert.False(db.ProjSignReports.AsNoTracking().Any(s => s.SignReportId == sign.SignReportId));
        }
        finally { Cleanup(report.ReportId); }
    }

    [Fact(DisplayName = "TC-RPTMOD-06 流程按钮状态规则：90 可启动，92/93 可流转，94/95/96 不可")]
    public void FlowButtons_StatusRules()
    {
        Assert.True(ReportModificationService.CanStartFlow(90));
        Assert.False(ReportModificationService.CanStartFlow(92));
        Assert.False(ReportModificationService.CanStartFlow(null));

        Assert.False(ReportModificationService.CanGotoFlow(90));
        Assert.True(ReportModificationService.CanGotoFlow(92));
        Assert.True(ReportModificationService.CanGotoFlow(93));
        Assert.False(ReportModificationService.CanGotoFlow(94));
        Assert.False(ReportModificationService.CanGotoFlow(95));
        Assert.False(ReportModificationService.CanGotoFlow(96));
        Assert.False(ReportModificationService.CanGotoFlow(null));
    }

    [Fact(DisplayName = "TC-RPTMOD-07 CountByProject：SQL 可翻译并按项目聚合修改次数")]
    public void CountByProject_TranslatesAndCounts()
    {
        var user = BackendSession.LoginAsTestUser();
        var report = CreateTempReport(user.UserId);
        try
        {
            new ReportModificationService().Create(report, "计数", null, null, false);

            using var db = new SageLightDbContext();
            var counts = ReportModificationService.CountByProject(db);

            Assert.True(counts.TryGetValue(ProjectId, out var count) && count >= 1,
                "项目报告修改次数未聚合到当前项目");
        }
        finally { Cleanup(report.ReportId); }
    }

    [Fact(DisplayName = "TC-RPTMOD-05 HasAny：无修改记录 false，有记录 true")]
    public void HasAny_ReflectsRecords()
    {
        var user = BackendSession.LoginAsTestUser();
        var report = CreateTempReport(user.UserId);
        try
        {
            var svc = new ReportModificationService();
            Assert.False(svc.HasAny(report.ReportId));

            svc.Create(report, "修改", null, null, false);

            Assert.True(svc.HasAny(report.ReportId));
        }
        finally { Cleanup(report.ReportId); }
    }

    [Fact(DisplayName = "TC-RPTMOD-04 修改原因必填且不超过50字")]
    public void Create_ValidatesTitle()
    {
        var user = BackendSession.LoginAsTestUser();
        var report = CreateTempReport(user.UserId);
        try
        {
            var svc = new ReportModificationService();
            Assert.Throws<ArgumentException>(() => svc.Create(report, "  ", null, null, false));
            Assert.Throws<ArgumentException>(() => svc.Create(report, new string('x', 51), null, null, false));
        }
        finally { Cleanup(report.ReportId); }
    }

    [Fact(DisplayName = "TC-RPTMOD-NUM-01 新建修改记录自动生成编号与文件夹名")]
    public void Create_AssignsModifyNumber()
    {
        var user = BackendSession.LoginAsTestUser();
        var report = CreateTempReport(user.UserId);
        try
        {
            using var db = new SageLightDbContext();
            var svc = new ReportModificationService(db);

            var first = svc.Create(report, "补充材料", DateTime.Now, "", false);
            Assert.False(string.IsNullOrWhiteSpace(report.ReportNumber));
            Assert.Equal(report.ReportNumber + "-修01", first.ModifyNumber);
            Assert.Equal(first.ModifyNumber, first.ModifyFolderName);

            var second = svc.Create(report, "再次补充", DateTime.Now, "", false);
            Assert.Equal(report.ReportNumber + "-修02", second.ModifyNumber);
        }
        finally { Cleanup(report.ReportId); }
    }

    private static ProjReportInfo CreateTempReport(int userId)
    {
        using var db = new SageLightDbContext();
        var report = new ProjReportInfo
        {
            ProjectId = ProjectId,
            SunReportNumber = $"测试修改-{Guid.NewGuid():N}",
            Status = 90,
            CreateTime = DateTime.Now,
            CreateUserId = userId
        };
        db.ProjReportInfos.Add(report);
        db.SaveChanges();
        return report;
    }

    private static string Physical(string relative) =>
        Path.Combine(FilesRoot, ProjectId.ToString(), relative.Replace('/', '\\'));

    private static void Cleanup(int reportId)
    {
        using var db = new SageLightDbContext();
        var signs = db.ProjSignReports.Where(s => s.ReportId == reportId).ToList();
        var guids = signs.Where(s => !string.IsNullOrWhiteSpace(s.TransationGuid))
            .Select(s => s.TransationGuid).ToList();
        if (guids.Count > 0)
            db.FlowDealTransations.Where(t => guids.Contains(t.TransationGuid)).ExecuteDelete();

        foreach (var sign in signs)
        {
            var path = ReportFolderNaming.ModFolder(sign);
            var msgIds = db.ProjChatMessages
                .Where(m => m.GroupId == ProjectId && m.FilePath == path)
                .Select(m => m.MessageId).ToList();
            if (msgIds.Count > 0)
                db.ProjMessageReadStatuses
                    .Where(r => r.MessageId.HasValue && msgIds.Contains(r.MessageId.Value))
                    .ExecuteDelete();
            db.ProjChatMessages.Where(m => m.GroupId == ProjectId && m.FilePath == path).ExecuteDelete();
            try { if (Directory.Exists(Physical(path))) Directory.Delete(Physical(path), true); } catch { }
        }

        db.ProjSignReports.Where(s => s.ReportId == reportId).ExecuteDelete();
        db.ProjReportInfos.Where(r => r.ReportId == reportId).ExecuteDelete();
    }
}
