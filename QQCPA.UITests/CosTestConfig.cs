using System;
using System.IO;
using System.Text.Json;
using COSXML;
using COSXML.Auth;
using QQCPA.FileServer;
using Xunit.Abstractions;
using Xunit.Sdk;

namespace QQCPA.UITests;

/// <summary>
/// COS 直连测试配置（桶名、地域、固定密钥），供 L1/L2/L3 用例与迁移对账共用，并提供两种取用方式：
/// <list type="bullet">
/// <item><see cref="CreateStorage"/>：返回 <see cref="ICosStorage"/> 封装（缺配置返回 null，测试自行跳过）；
/// 用于经由 FileServer 的存储层做端到端断言。</item>
/// <item><see cref="CreateClient"/>：返回原始 <see cref="CosXmlServer"/>（缺配置抛异常，守卫断言模式）；
/// 用于只读直连列举/Head 等审计场景。</item>
/// </list>
///
/// 密钥不入库：统一从 <c>QQCPA.FileServer/appsettings.local.json</c> 的 <c>Cos:*</c> 节读取
/// （该文件已被 .gitignore 忽略）。文件缺失或 Cos 节不完整时，<see cref="RequireCos"/> 会抛出
/// 带修复提示的 <see cref="XunitException"/>，与既有 RequireServer 守卫模式一致（不用 Skip）。
/// </summary>
public static class CosTestConfig
{
    /// <summary>设计文档约定的桶（appsettings.local.json 缺 Bucket 时兜底）。</summary>
    public const string DefaultBucket = "qqcpa-1253429497";

    /// <summary>设计文档约定的地域（appsettings.local.json 缺 Region 时兜底）。</summary>
    public const string DefaultRegion = "ap-beijing";

    /// <summary>固定密钥临时凭据有效期（秒）。</summary>
    private const long KeyDurationSeconds = 600;

    private static readonly Lazy<CosConfig> Cached = new(LoadConfig);

    /// <summary>定位到的 appsettings.local.json 绝对路径（文件不存在时为按约定推算的路径，便于报错）。</summary>
    public static string AppsettingsPath => Cached.Value.AppsettingsPath;

    public static string Bucket => Cached.Value.Bucket ?? DefaultBucket;

    public static string Region => Cached.Value.Region ?? DefaultRegion;

    /// <summary>SecretId；配置不可用时为空串。</summary>
    public static string SecretId => Cached.Value.SecretId ?? string.Empty;

    /// <summary>SecretKey；配置不可用时为空串。</summary>
    public static string SecretKey => Cached.Value.SecretKey ?? string.Empty;

    /// <summary>appsettings.local.json 存在且 Cos 节含 SecretId / SecretKey。</summary>
    public static bool IsAvailable => Cached.Value.Available;

    /// <summary>
    /// 配置不可用时抛 <see cref="XunitException"/>，让依赖 COS 的用例以明确原因失败，
    /// 而不是抛 NullReference / 认证失败之类的噪声。
    /// </summary>
    public static void RequireCos()
    {
        if (IsAvailable) return;

        throw new XunitException(
            $"COS 测试配置不可用：{AppsettingsPath} 不存在或其 Cos 节不完整。" +
            "请在 QQCPA.FileServer/appsettings.local.json 补上 Cos:Bucket / Cos:Region / Cos:SecretId / Cos:SecretKey" +
            "（该文件不入库，仅本机运行测试需要）。");
    }

    /// <summary>
    /// 构造 COS 存储层封装（FileServer 的 <see cref="ICosStorage"/> 实现）。
    /// 缺配置时返回 null 并（给了 <paramref name="out"/> 时）打印提示——调用方按「跳过真实桶用例」处理。
    /// </summary>
    public static ICosStorage? CreateStorage(ITestOutputHelper? @out = null)
    {
        if (!IsAvailable)
        {
            @out?.WriteLine("appsettings.local.json 无 Cos 配置：本机跳过真实桶集成测试（视为通过）");
            return null;
        }
        return new CosStorageService(Bucket, Region, SecretId, SecretKey);
    }

    /// <summary>
    /// 构造已签名的 COS 客户端。后续任务统一从这里取实例，避免各处重复拼装配置。
    /// SDK 5.4.51 的客户端类型是 <see cref="CosXmlServer"/>（实现 CosXml 接口）。
    /// 注意：5.4.51 没有 GetBucketAsync/HeadObjectAsync 等异步方法，用同步的
    /// GetBucket/HeadObject/PutObject/DeleteObject 系列。
    /// </summary>
    public static CosXmlServer CreateClient()
    {
        RequireCos();

        var config = new CosXmlConfig.Builder()
            .SetRegion(Region)
            .IsHttps(true)
            .SetDebugLog(false)
            .Build();

        // 固定密钥（SecretId/SecretKey），进程内不刷新。
        var provider = new DefaultQCloudCredentialProvider(SecretId, SecretKey, KeyDurationSeconds);
        return new CosXmlServer(config, provider);
    }

    private static CosConfig LoadConfig()
    {
        var path = LocateAppsettings();
        var result = new CosConfig { AppsettingsPath = path };
        if (!File.Exists(path)) return result;

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            if (doc.RootElement.TryGetProperty("Cos", out var cos) && cos.ValueKind == JsonValueKind.Object)
            {
                result.Bucket = ReadString(cos, "Bucket");
                result.Region = ReadString(cos, "Region");
                result.SecretId = ReadString(cos, "SecretId");
                result.SecretKey = ReadString(cos, "SecretKey");
            }
        }
        catch (JsonException)
        {
            // JSON 损坏与「缺 Cos 节」同样处理：按不可用返回，由 RequireCos 给出提示。
        }

        result.Available = !string.IsNullOrWhiteSpace(result.SecretId)
                           && !string.IsNullOrWhiteSpace(result.SecretKey);
        return result;
    }

    private static string? ReadString(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
    }

    /// <summary>
    /// 从测试运行目录（或当前工作目录）逐级向上找 <c>QQCPA.FileServer/appsettings.local.json</c>。
    /// 测试输出目录为 QQCPA.UITests/bin/Debug/net9.0-windows，向上 4 级即仓库根；
    /// 用逐级查找而非写死层级，避免目录结构变化（如加 RID/Platform 子目录）后定位失败。
    /// </summary>
    private static string LocateAppsettings()
    {
        var relative = Path.Combine("QQCPA.FileServer", "appsettings.local.json");
        foreach (var start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            for (var dir = new DirectoryInfo(start); dir != null; dir = dir.Parent)
            {
                var candidate = Path.Combine(dir.FullName, relative);
                if (File.Exists(candidate)) return Path.GetFullPath(candidate);
            }
        }

        // 兜底：报告期望路径，方便按提示补文件。
        return Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", relative));
    }

    private sealed class CosConfig
    {
        public required string AppsettingsPath { get; init; }

        public string? Bucket { get; set; }

        public string? Region { get; set; }

        public string? SecretId { get; set; }

        public string? SecretKey { get; set; }

        public bool Available { get; set; }
    }
}
