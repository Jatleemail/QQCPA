using Microsoft.Extensions.Configuration;

namespace QQCPA.FileServer;

/// <summary>文件存储后端。Cos = 腾讯云 COS（主存储 + 本地灾备副本）；Local = 仅部署服务器本地盘。</summary>
public enum StorageMode
{
    Cos,
    Local,
}

/// <summary>
/// 部署期存储配置：开关（Storage:Mode）与四个本机根。
/// 由 FileServer 在 appsettings.local.json 之后叠加 storage.json 读取；
/// storage.json 不进 publish 输出，重发布不会覆盖现场开关和根。
/// </summary>
public sealed record StorageSettings(
    StorageMode Mode,
    string ChatRoot,
    string ProjectFilesRoot,
    string KnowledgeRoot,
    string LegacyRoot)
{
    public static StorageSettings Load(IConfiguration configuration)
    {
        var raw = configuration["Storage:Mode"];
        var mode = StorageMode.Cos;
        if (!string.IsNullOrWhiteSpace(raw) &&
            (!Enum.TryParse(raw.Trim(), ignoreCase: true, out mode) || !Enum.IsDefined(mode)))
        {
            throw new InvalidOperationException(
                $"Storage:Mode 值非法: '{raw}'；允许值: Cos、Local");
        }

        var ftpRoot = Get(configuration, "FtpServer:RootPath", @"C:\QQCPA_Files");
        return new StorageSettings(
            mode,
            Get(configuration, "Chat:RootPath", @"C:\QQCPA_ChatFiles"),
            Get(configuration, "ProjectFiles:RootPath", @"C:\QQCPA_ProjectFiles"),
            Get(configuration, "Knowledge:RootPath", ftpRoot),
            Get(configuration, "Storage:LegacyRoot", @"C:\QQCPA_LegacyFiles"));
    }

    private static string Get(IConfiguration configuration, string key, string fallback)
    {
        var value = configuration[key];
        return string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
    }
}
