namespace QQCPA.Server.Services;

/// <summary>把业务状态文本映射为列表状态胶囊的 CSS 类（外勤台账视觉）。</summary>
public static class UiStatus
{
    public static string CssClass(string? status) => status switch
    {
        "活动" or "未启动" or "潜在" => "status-active",
        "进行中" => "status-process",
        "审核中" => "status-warn",
        "已完成" or "完成" => "status-done",
        "已终止" or "已完结" or "已结束" or "完结" => "status-end",
        _ => string.Empty,
    };
}
