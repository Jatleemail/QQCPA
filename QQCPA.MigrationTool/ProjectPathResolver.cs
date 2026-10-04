namespace QQCPA.MigrationTool;

/// <summary>迁移落点：项目 ID + 历史文件分类目录（spec 2026-10-04 §3）。</summary>
public sealed record ProjectTarget(int ProjectId, string CategoryFolder)
{
    /// <summary>目标相对路径（相对 ProjectFiles 根）。</summary>
    public string RelativePath => $"{ProjectId}/历史文件/{CategoryFolder}";
}

/// <summary>Upload\Project\Project\{分类}\{id} → ProjectTarget 的解析规则（纯函数，委托注入 DB 查询）。
/// 解析失败返回 null → 调用方落 _orphan。</summary>
public static class ProjectPathResolver
{
    public const string BaseCategory = "基本信息";
    public const string ReportCategoryPrefix = "报告信息 # ";
    public const string ReportModCategoryPrefix = "报告修改 # ";
    public const string CommunicationCategory = "沟通记录";
    public const string SummaryCategory = "总结";
    public const string HistoryRootName = "历史文件";

    public static ProjectTarget? Resolve(string category, int id,
        Func<int, bool> projectExists,
        Func<int, int?> reportToProject,
        Func<int, int?> signReportToReport)
    {
        switch (category)
        {
            case "Base":
                return projectExists(id) ? new ProjectTarget(id, BaseCategory) : null;
            case "Communication":
                return projectExists(id) ? new ProjectTarget(id, CommunicationCategory) : null;
            case "Summary":
                return projectExists(id) ? new ProjectTarget(id, SummaryCategory) : null;
            case "Report":
                var pid = reportToProject(id);
                return pid is > 0 ? new ProjectTarget(pid.Value, ReportCategoryPrefix + id) : null;
            case "ReportModification":
                var rid = signReportToReport(id);
                if (rid is not > 0) return null;
                var pid2 = reportToProject(rid.Value);
                return pid2 is > 0 ? new ProjectTarget(pid2.Value, ReportModCategoryPrefix + id) : null;
            default:
                return null;
        }
    }
}
