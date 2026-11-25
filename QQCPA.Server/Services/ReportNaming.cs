namespace QQCPA.Server.Services;

/// <summary>报告名称 = 项目名 + "-" + 报告自身的子服务类名（≤200）。</summary>
public static class ReportNaming
{
    public static string Build(string? projectName, string? subServiceName)
    {
        var name = $"{projectName?.Trim()}-{subServiceName?.Trim()}".Trim('-');
        if (name.Length == 0) name = "未命名报告";
        return name.Length > 200 ? name[..200] : name;
    }
}
