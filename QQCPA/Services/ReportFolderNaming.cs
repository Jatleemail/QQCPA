using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Linq;

namespace QQCPA.Services;

/// <summary>报告/修改文件夹路径解析：优先用记录上钉死的文件夹名（新记录=编号），
/// 历史记录没有文件夹名时回退到迁移落点的旧名。</summary>
public static class ReportFolderNaming
{
    public static string ReportFolderName(ProjReportInfo report) =>
        string.IsNullOrWhiteSpace(report?.ReportFolderName)
            ? $"{ProjectFileLayout.ReportCategoryPrefix}{report!.ReportId}"
            : report.ReportFolderName;

    public static string ReportFolder(ProjReportInfo report) =>
        $"{ProjectFileLayout.HistoryRoot}/{ReportFolderName(report)}";

    public static string ModFolderName(ProjSignReport sign) =>
        string.IsNullOrWhiteSpace(sign?.ModifyFolderName)
            ? $"{ProjectFileLayout.ReportModCategoryPrefix}{sign!.SignReportId}"
            : sign.ModifyFolderName;

    public static string ModFolder(ProjSignReport sign) =>
        $"{ProjectFileLayout.HistoryRoot}/{ModFolderName(sign)}";

    /// <summary>本项目全部报告/修改文件夹路径（含旧名），供文件面板判定群成员上传权限。</summary>
    public static HashSet<string> LoadFolderPaths(SageLightDbContext db, int projectId)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (projectId <= 0 || db == null) return set;

        var reports = db.ProjReportInfos.AsNoTracking()
            .Where(r => r.ProjectId == projectId)
            .Select(r => new { r.ReportId, r.ReportFolderName })
            .ToList();
        foreach (var r in reports)
            set.Add($"{ProjectFileLayout.HistoryRoot}/"
                    + (string.IsNullOrWhiteSpace(r.ReportFolderName)
                        ? $"{ProjectFileLayout.ReportCategoryPrefix}{r.ReportId}"
                        : r.ReportFolderName));

        var signs = (from s in db.ProjSignReports.AsNoTracking()
                     join r in db.ProjReportInfos.AsNoTracking() on s.ReportId equals r.ReportId
                     where r.ProjectId == projectId
                     select new { s.SignReportId, s.ModifyFolderName }).ToList();
        foreach (var s in signs)
            set.Add($"{ProjectFileLayout.HistoryRoot}/"
                    + (string.IsNullOrWhiteSpace(s.ModifyFolderName)
                        ? $"{ProjectFileLayout.ReportModCategoryPrefix}{s.SignReportId}"
                        : s.ModifyFolderName));
        return set;
    }
}
