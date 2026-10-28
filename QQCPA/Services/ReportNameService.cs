using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using System;
using System.Linq;

namespace QQCPA.Services;

/// <summary>报告名称生成：项目名称 + "-" + 服务子类名称。</summary>
public static class ReportNameService
{
    public const int MaxLength = 200;

    public static string Build(string? projectName, string? subServiceName)
    {
        var project = (projectName ?? string.Empty).Trim();
        var sub = (subServiceName ?? string.Empty).Trim();
        if (project.Length == 0) return sub;
        if (sub.Length == 0) return project;
        var name = project + "-" + sub;
        return name.Length <= MaxLength ? name : name[..MaxLength];
    }

    public static string BuildForReport(SageLightDbContext db, ProjReportInfo report)
    {
        var project = db.ProjBaseInfos.AsNoTracking()
            .Where(p => p.ProjectId == report.ProjectId)
            .Select(p => new { p.Name, p.SubServiceTypeId })
            .FirstOrDefault();

        var subId = report.SunServiceTypeId ?? project?.SubServiceTypeId;
        var subName = subId.HasValue
            ? db.SysFileDictionaries.AsNoTracking()
                .Where(d => d.FileDictionaryId == subId.Value)
                .Select(d => d.Name)
                .FirstOrDefault()
            : null;

        return Build(project?.Name, subName);
    }

    public static void RefreshForReport(SageLightDbContext db, ProjReportInfo report)
    {
        report.ReportName = BuildForReport(db, report);
    }

    public static int RefreshForProject(SageLightDbContext db, int projectId)
    {
        var reports = db.ProjReportInfos.Where(r => r.ProjectId == projectId).ToList();
        foreach (var report in reports)
            report.ReportName = BuildForReport(db, report);
        return reports.Count;
    }
}
