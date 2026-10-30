using Microsoft.EntityFrameworkCore;
using QQCPA.Data;
using QQCPA.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace QQCPA.Services;

/// <summary>报告唯一编号与修改编号的生成。
/// 报告：项目名称 + 服务子类名称 + 四位序号；序号在同名前缀内递增
/// （项目名 + 子类名相同即共用计数器，避免同名项目撞号）。
/// 修改：报告编号 + "-修" + 两位序号（按报告内递增）。生成后不再重算。</summary>
public static class ReportNumberService
{
    public const int MaxFolderNameLength = 200;

    public static string BuildReportNumber(string? projectName, string? subServiceName, int sequence)
        => (projectName ?? "").Trim() + (subServiceName ?? "").Trim() + sequence.ToString("0000");

    public static string BuildModifyNumber(string reportNumber, int sequence)
        => $"{reportNumber}-修{sequence:00}";

    /// <summary>Windows 单段文件名上限 255；截断前面部分并保留末尾序号。</summary>
    public static string TruncateFolderName(string name, int max = MaxFolderNameLength)
    {
        if (string.IsNullOrEmpty(name) || name.Length <= max) return name ?? "";
        var match = Regex.Match(name, @"(\d{4}(?:-修\d{2})?)$");
        var suffix = match.Success ? match.Groups[1].Value : "";
        if (suffix.Length == 0) return name[..max];
        var head = name[..^suffix.Length];
        var keep = Math.Max(0, max - suffix.Length);
        return (head.Length > keep ? head[..keep] : head) + suffix;
    }

    /// <summary>报告没有编号时生成并保存；已有编号直接返回（不可变）。</summary>
    public static string? EnsureReportNumber(SageLightDbContext db, ProjReportInfo report)
    {
        if (report == null) return null;
        if (!string.IsNullOrWhiteSpace(report.ReportNumber)) return report.ReportNumber;

        var project = db.ProjBaseInfos.AsNoTracking()
            .FirstOrDefault(p => p.ProjectId == report.ProjectId);
        if (project == null) return null;

        var subId = report.SunServiceTypeId ?? project.SubServiceTypeId;
        var subName = subId.HasValue
            ? db.SysFileDictionaries.AsNoTracking()
                .Where(d => d.FileDictionaryId == subId.Value)
                .Select(d => d.Name).FirstOrDefault()
            : null;

        var prefix = (project.Name ?? "").Trim() + (subName ?? "").Trim();
        var existing = prefix.Length == 0
            ? new List<string>()
            : db.ProjReportInfos.AsNoTracking()
                .Where(r => r.ReportNumber != null && r.ReportNumber.StartsWith(prefix))
                .Select(r => r.ReportNumber)
                .ToList();

        var maxSeq = existing
            .Where(n => n.Length > prefix.Length)
            .Select(n => ParseTail(n, 4))
            .DefaultIfEmpty(0)
            .Max();

        var number = BuildReportNumber(project.Name, subName, maxSeq + 1);

        report.ReportNumber = number;
        if (string.IsNullOrWhiteSpace(report.ReportFolderName))
            report.ReportFolderName = TruncateFolderName(number);

        // 调用点可能传入 AsNoTracking 的副本：同步给同一 DbContext 里的跟踪实体再保存。
        var tracked = db.ProjReportInfos.Find(report.ReportId);
        if (tracked != null && !ReferenceEquals(tracked, report))
        {
            tracked.ReportNumber = report.ReportNumber;
            if (string.IsNullOrWhiteSpace(tracked.ReportFolderName))
                tracked.ReportFolderName = report.ReportFolderName;
        }
        db.SaveChanges();
        return number;
    }

    /// <summary>该报告的下一个修改编号；确保报告先有编号。</summary>
    public static string? NextModifyNumber(SageLightDbContext db, ProjReportInfo report)
    {
        var reportNumber = EnsureReportNumber(db, report);
        if (string.IsNullOrWhiteSpace(reportNumber)) return null;

        var existing = db.ProjSignReports.AsNoTracking()
            .Where(s => s.ReportId == report.ReportId && s.ModifyNumber != null)
            .Select(s => s.ModifyNumber)
            .ToList();
        var prefix = reportNumber + "-修";
        var maxSeq = existing
            .Where(n => n.StartsWith(prefix, StringComparison.Ordinal))
            .Select(n => ParseTail(n, 2))
            .DefaultIfEmpty(0)
            .Max();
        return BuildModifyNumber(reportNumber, maxSeq + 1);
    }

    private static int ParseTail(string value, int digits)
    {
        if (value.Length < digits) return 0;
        return int.TryParse(value[^digits..], out var seq) ? seq : 0;
    }
}
