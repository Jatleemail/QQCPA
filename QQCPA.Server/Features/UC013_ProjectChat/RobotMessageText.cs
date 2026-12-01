namespace QQCPA.Server.Features.UC013_ProjectChat;

/// <summary>
/// H5 端钉钉机器人提醒文案（与 WPF DingTalkNotifyService 同模板；两端各自持有副本，
/// 修改任一侧需同步另一侧）。项目名带超链接指向项目详情页（App:PublicBaseUrl + /projects/{id}），
/// 公网地址未配置时退化为纯文本。
/// </summary>
public static class RobotMessageText
{
    public const string AppPrefix = "QQCPA";

    /// <summary>项目详情页链接：baseUrl 空白返回 null（退化纯文本），否则去尾斜杠拼 /projects/{id}。</summary>
    public static string? BuildProjectUrl(int projectId, string? baseUrl)
    {
        if (string.IsNullOrWhiteSpace(baseUrl)) return null;
        var trimmed = baseUrl.Trim().TrimEnd('/');
        return trimmed.Length == 0 ? null : $"{trimmed}/projects/{projectId}";
    }

    /// <summary>项目名 markdown 链接文本；url 为 null 时原样返回项目名（纯文本退化）。</summary>
    public static string ProjectNameMarkdown(string projectName, string? projectUrl)
        => projectUrl is null ? projectName
           : $"[{EscapeMarkdownLinkText(projectName)}]({projectUrl})";

    /// <summary>对链接文本里的 markdown 特殊字符（\ [ ]）加反斜杠转义，防止项目名破坏链接渲染。</summary>
    public static string EscapeMarkdownLinkText(string text)
        => (text ?? string.Empty)
            .Replace("\\", "\\\\")
            .Replace("[", "\\[")
            .Replace("]", "\\]");

    /// <summary>sampleMarkdown 的 title（通知栏预览/卡片标题）。</summary>
    public static string BuildTitle(string projectName) => $"{AppPrefix}·{projectName}";

    public static string BuildTextMessage(
        string projectName, string senderName, string content, string? projectUrl = null)
        => $"【{AppPrefix}·{ProjectNameMarkdown(projectName, projectUrl)}】{senderName}：{content ?? string.Empty}";

    /// <summary>文件上传提醒（H5 群聊域）：≤3 全列，>3 列前 3 + 等 N 个文件。</summary>
    public static string BuildUploadMessage(
        string projectName, string senderName, IReadOnlyList<string> fileNames, string? projectUrl = null)
    {
        var names = (fileNames ?? Array.Empty<string>()).ToList();
        var listed = names.Count <= 3
            ? string.Join("、", names)
            : string.Join("、", names.Take(3)) + $" 等 {names.Count} 个文件";
        return $"【{AppPrefix}·{ProjectNameMarkdown(projectName, projectUrl)}】{senderName} 上传了文件 {listed}（聊天）";
    }
}
