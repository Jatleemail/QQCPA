using QQCPA.Data;
using QQCPA.Models;
using System;
using System.Linq;

namespace QQCPA.Services;

public sealed class ReportInfoInput
{
    public int? ServiceCompanyId { get; set; }
    public string SunReportNumber { get; set; }
    public int? SunServiceTypeId { get; set; }
    public int? ReportNum { get; set; }
    public short? ReportType { get; set; }
    public string AccountantLeader { get; set; }
    public string PreventMark { get; set; }
    public string TakenPerson { get; set; }
    public short? TakenType { get; set; }
    public DateTime? ReportTime { get; set; }
    public DateTime? BeginTime { get; set; }
    public DateTime? EndTime { get; set; }
}

/// <summary>报告主表 CRUD（ProjectWindow 与新报告窗口共用）。</summary>
public static class ReportInfoService
{
    public const short NotStartStatus = 90;

    public static ProjReportInfo Create(SageLightDbContext db, int projectId, int? userId)
    {
        var report = new ProjReportInfo
        {
            ProjectId = projectId,
            CreateTime = DateTime.Now,
            CreateUserId = userId,
            Status = NotStartStatus,
            TransationGuid = Guid.NewGuid().ToString().ToUpperInvariant()
        };
        db.ProjReportInfos.Add(report);
        db.SaveChanges();
        ReportNameService.RefreshForReport(db, report);
        db.SaveChanges();
        return report;
    }

    public static void Save(SageLightDbContext db, ProjReportInfo report, ReportInfoInput input)
    {
        report.ServiceCampanyId = input.ServiceCompanyId;
        report.SunReportNumber = input.SunReportNumber;
        report.SunServiceTypeId = input.SunServiceTypeId;
        report.ReportNum = input.ReportNum;
        report.ReportType = input.ReportType;
        report.AccountantLeader = input.AccountantLeader;
        report.PreventMark = input.PreventMark;
        report.TakenPerson = input.TakenPerson;
        report.TakenType = input.TakenType;
        report.ReportTime = input.ReportTime;
        report.BeginTime = input.BeginTime;
        report.EndTime = input.EndTime;
        ReportNameService.RefreshForReport(db, report);
        ReportNumberService.EnsureReportNumber(db, report);
        db.SaveChanges();
    }

    public static bool HasSignRecords(SageLightDbContext db, int reportId)
        => db.ProjSignReports.Any(s => s.ReportId == reportId);

    public static bool Delete(SageLightDbContext db, int reportId)
    {
        if (HasSignRecords(db, reportId)) return false;
        var report = db.ProjReportInfos.Find(reportId);
        if (report == null) return false;
        db.ProjReportInfos.Remove(report);
        db.SaveChanges();
        return true;
    }
}
