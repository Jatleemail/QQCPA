using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;

namespace QQCPA.UITests;

/// <summary>
/// 测试造服务器的真实文件：经 HTTP 分块上传端点（init/chunk/complete）。
/// COS 迁移后 exists/清单/删除都读 COS，直接写本地盘不再生效（本地副本只是灾备）。
/// </summary>
public static class ServerProbeFiles
{
    private static readonly HttpClient Http = new() { BaseAddress = new Uri("http://localhost:5000") };

    /// <summary>经 {apiPrefix} 域（chat/projectfiles）上传一个文件；COS 与本地副本双写。</summary>
    public static async Task UploadAsync(string apiPrefix, int projectId, string relativePath, byte[] content)
    {
        var api = $"/api/{apiPrefix}";
        var fileName = relativePath.Split('/').Last();
        using var initResp = await Http.PostAsJsonAsync($"{api}/upload/init",
            new { projectId, relativePath, fileName, totalSize = content.Length });
        initResp.EnsureSuccessStatusCode();
        using var initDoc = JsonDocument.Parse(await initResp.Content.ReadAsStringAsync());
        var uploadId = initDoc.RootElement.GetProperty("uploadId").GetString();
        using var chunkResp = await Http.PostAsync(
            $"{api}/upload/chunk?uploadId={uploadId}&offset=0", new ByteArrayContent(content));
        chunkResp.EnsureSuccessStatusCode();
        using var doneResp = await Http.PostAsJsonAsync($"{api}/upload/complete",
            new { uploadId, projectId, relativePath, totalSize = content.Length });
        doneResp.EnsureSuccessStatusCode();
    }

    /// <summary>经 mkdir 端点建空目录（COS 标记对象 + 本地目录）。</summary>
    public static async Task MkdirAsync(string apiPrefix, int projectId, string relativePath)
    {
        using var resp = await Http.PostAsJsonAsync($"/api/{apiPrefix}/mkdir",
            new { projectId, relativePath });
        resp.EnsureSuccessStatusCode();
    }

    /// <summary>直删 COS 探测前缀（清理测试残留；聊天域无删除端点时用）。</summary>
    public static void CleanupCos(string apiPrefix, int projectId, string prefix)
    {
        var cos = CosTestConfig.CreateStorage();
        if (cos is null) return;
        var key = apiPrefix switch
        {
            "chat" => $"QQCPA/Chat/{projectId}/{prefix}/",
            "knowledge" => $"QQCPA/{prefix}/",   // knowledge 的相对路径已以 Knowledge/… 开头
            _ => $"QQCPA/ProjectFiles/{projectId}/{prefix}/",
        };
        try { cos.DeletePrefixAsync(key).GetAwaiter().GetResult(); }
        catch { /* 尽力而为 */ }
    }
}
