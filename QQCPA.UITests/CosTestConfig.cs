using System;
using System.IO;
using System.Text.Json;
using QQCPA.FileServer;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 测试共用的 COS 配置装载：合并读 QQCPA.FileServer 的 appsettings.json（Bucket/Region）
/// 与 appsettings.local.json（SecretId/SecretKey，不入库）。缺配置返回 null（测试自行跳过）。
/// </summary>
public static class CosTestConfig
{
    public static ICosStorage? CreateStorage(ITestOutputHelper? @out = null)
    {
        var dir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../QQCPA.FileServer"));
        if (!File.Exists(Path.Combine(dir, "appsettings.json"))) return null;

        string? bucket = null, region = null, sid = null, skey = null;
        foreach (var name in new[] { "appsettings.json", "appsettings.local.json" })
        {
            var path = Path.Combine(dir, name);
            if (!File.Exists(path)) continue;
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            if (!doc.RootElement.TryGetProperty("Cos", out var cos)) continue;
            if (cos.TryGetProperty("Bucket", out var b) && b.GetString() is { } bv) bucket = bv;
            if (cos.TryGetProperty("Region", out var r) && r.GetString() is { } rv) region = rv;
            if (cos.TryGetProperty("SecretId", out var s) && s.GetString() is { } sv) sid = sv;
            if (cos.TryGetProperty("SecretKey", out var k) && k.GetString() is { } kv) skey = kv;
        }
        if (string.IsNullOrEmpty(bucket) || string.IsNullOrEmpty(region) ||
            string.IsNullOrEmpty(sid) || string.IsNullOrEmpty(skey))
        {
            @out?.WriteLine("appsettings.local.json 无 Cos 配置：本机跳过真实桶集成测试（视为通过）");
            return null;
        }
        return new CosStorageService(bucket, region, sid, skey);
    }
}
