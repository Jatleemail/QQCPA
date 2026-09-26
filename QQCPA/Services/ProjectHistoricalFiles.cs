using QQCPA.Data;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.EntityFrameworkCore;

namespace QQCPA.Services;

/// <summary>历史文件行（File_Management）+ 来源标注（spec 2026-09-16 §5.3）。
/// UploaderName 由 CreateUserId join Sys_User 得来；查无此用户时为空串（不落 id 数字）。</summary>
public sealed record HistoricalFileItem(
    int FileId, string Name, string SourceLabel, long? FileSize, DateTime CreateTime, string FullPath,
    string UploaderName = "");

/// <summary>项目历史文件加载与来源标注：report 匹配优先于 project 匹配，
/// 沿用现状 FullPath.Contains 模糊规则（spec §12.2 不收紧也不放宽）。
/// File_Management 全表仅数百行，内存过滤即可。</summary>
public static class ProjectHistoricalFiles
{
    public const string BasicSourceLabel = "基本信息";
    public const string ReportSourceLabel = "报告信息";

    public static IReadOnlyList<HistoricalFileItem> Load(SageLightDbContext db, int projectId,
        IReadOnlyList<ProjReportInfo> reports)
    {
        var rows = db.FileManagements.AsNoTracking().Where(f => f.FullPath != null).ToList();

        // 上传人姓名一次批量查（与 FileManagementPage 同款 userMap）：候选行先全取，再按去重 id 查一次，
        // 绝不逐行查库。查无此用户（id=0 / 用户已删）不落 id 数字——列窄，数字是噪音。
        var uploaderIds = rows.Select(r => r.CreateUserId).Distinct().ToList();
        var uploaderNames = db.SysUsers.AsNoTracking()
            .Where(u => uploaderIds.Contains(u.UserId))
            .ToDictionary(u => u.UserId, u => u.Name);

        var result = new List<HistoricalFileItem>();
        foreach (var row in rows)
        {
            var full = row.FullPath!;
            var report = reports.FirstOrDefault(r => full.Contains(r.ReportId.ToString()));
            string label;
            if (report is not null)
                label = string.IsNullOrWhiteSpace(report.SunReportNumber)
                    ? $"{ReportSourceLabel}·#{report.ReportId}"
                    : $"{ReportSourceLabel}·{report.SunReportNumber}";
            else if (full.Contains(projectId.ToString()))
                label = BasicSourceLabel;
            else
                continue;   // 属其他模块的行，不进面板

            result.Add(new HistoricalFileItem(row.FileId, row.Name ?? "", label, row.FileSize, row.CreateTime, full,
                uploaderNames.TryGetValue(row.CreateUserId, out var uploader) ? uploader : ""));
        }
        return result.OrderByDescending(x => x.CreateTime).ToList();
    }
}
