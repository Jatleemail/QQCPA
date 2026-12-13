using Microsoft.Extensions.Configuration;
using QQCPA.FileServer;

namespace QQCPA.CosMigrator;

/// <summary>
/// 与 FileServer 同源的部署配置：开关、四个根、COS 桶/地域/密钥。
/// 读取顺序 appsettings.json → appsettings.local.json → storage.json（后者最高）。
/// </summary>
public sealed record StorageConfig(
    StorageSettings Settings,
    string CosBucket,
    string CosRegion,
    string? CosSecretId,
    string? CosSecretKey)
{
    public static StorageConfig Load(string fileServerDir)
    {
        var dir = Path.GetFullPath(fileServerDir);
        var appsettings = Path.Combine(dir, "appsettings.json");
        if (!File.Exists(appsettings))
            throw new InvalidOperationException($"FileServer 配置目录缺少 appsettings.json: {dir}");

        var config = new ConfigurationBuilder()
            .SetBasePath(dir)
            .AddJsonFile("appsettings.json", optional: false)
            .AddJsonFile("appsettings.local.json", optional: true)
            .AddJsonFile("storage.json", optional: true)
            .Build();

        return new StorageConfig(
            StorageSettings.Load(config),
            config["Cos:Bucket"] ?? "qqcpa-1253429497",
            config["Cos:Region"] ?? "ap-beijing",
            config["Cos:SecretId"],
            config["Cos:SecretKey"]);
    }

    public StorageRoots ToRoots()
        => new(Settings.ChatRoot, Settings.ProjectFilesRoot, Settings.KnowledgeRoot, Settings.LegacyRoot);

    public bool HasCosCredentials
        => !string.IsNullOrWhiteSpace(CosSecretId) && !string.IsNullOrWhiteSpace(CosSecretKey);

    // 记录类型默认 ToString 会带上密钥；覆盖为不含密钥的形式。
    public override string ToString()
        => $"StorageConfig {{ Mode = {Settings.Mode}, Bucket = {CosBucket}, Region = {CosRegion} }}";
}
