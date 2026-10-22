namespace QQCPA.Services;

/// <summary>项目文件管理中的报告/修改文件夹命名（与迁移工具落点一致）。</summary>
public static class ProjectFileLayout
{
    public const string HistoryRoot = "历史文件";
    public const string ReportCategoryPrefix = "报告信息 # ";
    public const string ReportModCategoryPrefix = "报告修改 # ";

    public static string ReportFolder(int reportId) => $"{HistoryRoot}/{ReportCategoryPrefix}{reportId}";
    public static string ReportModFolder(int signReportId) => $"{HistoryRoot}/{ReportModCategoryPrefix}{signReportId}";
}
