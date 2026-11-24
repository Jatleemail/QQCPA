using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using QQCPA.Services;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>
/// 续传所需的两个只读端点直测（真 HTTP，非 mock）。
/// 前置：FileServer 在线（http://localhost:5000/healthz 返回 ok）。
/// </summary>
[Collection("QQCPA Backend")]
public class ChatUploadEndpointTests
{
    private const int ProjectId = 52987;
    private const string ServerChatRoot = @"C:\QQCPA_ChatFiles";
    private const string DriveRootedHosts = "C:/Windows/System32/drivers/etc/hosts";
    private static readonly HttpClient Http = new() { BaseAddress = new Uri("http://localhost:5000") };

    private readonly ITestOutputHelper _out;

    public ChatUploadEndpointTests(ITestOutputHelper output) => _out = output;

    /// <summary>经聊天上传端点造一个真实文件（COS 迁移后 exists/folder 读 COS，直接写本地盘已不够）。
    /// 完成双写后本地与 COS 都有该文件。</summary>
    private static async Task UploadViaEndpointAsync(int projectId, string relativePath, byte[] content)
    {
        var fileName = relativePath.Split('/').Last();
        using (var initResp = await Http.PostAsJsonAsync($"/api/chat/upload/init",
            new { projectId, relativePath, fileName, totalSize = content.Length }))
        {
            initResp.EnsureSuccessStatusCode();
            using var initDoc = JsonDocument.Parse(await initResp.Content.ReadAsStringAsync());
            var uploadId = initDoc.RootElement.GetProperty("uploadId").GetString();
            using var chunkResp = await Http.PostAsync(
                $"/api/chat/upload/chunk?uploadId={uploadId}&offset=0", new ByteArrayContent(content));
            chunkResp.EnsureSuccessStatusCode();
            using var doneResp = await Http.PostAsJsonAsync($"/api/chat/upload/complete",
                new { uploadId, projectId, relativePath, totalSize = content.Length });
            doneResp.EnsureSuccessStatusCode();
        }
    }

    /// <summary>清理本测试类在 COS 上留下的探测对象（聊天域没有删除端点，直删存储层）。</summary>
    private static void CleanupCosPrefix(string prefix)
    {
        var cos = CosTestConfig.CreateStorage();
        if (cos is null) return;
        try { cos.DeletePrefixAsync(prefix).GetAwaiter().GetResult(); } catch { /* 尽力而为 */ }
    }

    private static void RequireServer()
    {
        var resp = Http.GetAsync("/healthz").GetAwaiter().GetResult();
        Assert.True(resp.IsSuccessStatusCode, "FileServer 未在线：先启动 QQCPA.FileServer（http://localhost:5000/healthz）");
    }

    [Fact(DisplayName = "TC-CHATAPI-01 exists 端点只回已存在路径，坏路径进 invalid 且不拖垮整批")]
    public async Task ExistsEndpoint_ReturnsOnlyExisting_SeparatesInvalid()
    {
        RequireServer();

        // 造两个真实文件（经上传端点双写 COS+本地）+ 一个不存在的路径 + 一个非法路径
        var dir = Path.Combine(ServerChatRoot, ProjectId.ToString(), "ExistsProbe");
        await UploadViaEndpointAsync(ProjectId, "ExistsProbe/a.txt", "a"u8.ToArray());
        await UploadViaEndpointAsync(ProjectId, "ExistsProbe/b.txt", "bb"u8.ToArray());

        try
        {
            var payload = new
            {
                projectId = ProjectId,
                paths = new[] { "ExistsProbe/a.txt", "ExistsProbe/b.txt", "ExistsProbe/missing.txt", "ExistsProbe/../escape.txt" }
            };
            using var resp = await Http.PostAsJsonAsync("/api/chat/upload/exists", payload);
            resp.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());

            var existing = doc.RootElement.GetProperty("existing").EnumerateArray().Select(e => e.GetString()!).ToList();
            var invalid = doc.RootElement.GetProperty("invalid").EnumerateArray().Select(e => e.GetString()!).ToList();
            _out.WriteLine($"existing={string.Join(",", existing)} invalid={string.Join(",", invalid)}");

            Assert.Equal(new[] { "ExistsProbe/a.txt", "ExistsProbe/b.txt" }, existing.OrderBy(x => x).ToArray());
            Assert.Contains("ExistsProbe/../escape.txt", invalid);
            Assert.DoesNotContain("ExistsProbe/missing.txt", existing);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
            CleanupCosPrefix($"QQCPA/Chat/{ProjectId}/ExistsProbe/");
        }
    }

    [Fact(DisplayName = "TC-CHATAPI-02 folder 端点列举文件与大小，前缀不存在返回空清单而非 404")]
    public async Task FolderEndpoint_ListsFiles_EmptyWhenPrefixMissing()
    {
        RequireServer();

        var dir = Path.Combine(ServerChatRoot, ProjectId.ToString(), "FolderProbe");
        // 清单读 COS：经上传端点造数据
        await UploadViaEndpointAsync(ProjectId, "FolderProbe/sub/c.txt", "ccc"u8.ToArray());

        try
        {
            using (var resp = await Http.GetAsync($"/api/chat/upload/folder?projectId={ProjectId}&prefix=FolderProbe"))
            {
                resp.EnsureSuccessStatusCode();
                using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
                var files = doc.RootElement.GetProperty("files").EnumerateArray().ToList();
                _out.WriteLine($"files={string.Join(",", files.Select(f => f.GetProperty("path").GetString()))}");
                Assert.Single(files);
                Assert.Equal("FolderProbe/sub/c.txt", files[0].GetProperty("path").GetString());
                Assert.Equal(3, files[0].GetProperty("size").GetInt64());
                Assert.False(doc.RootElement.GetProperty("truncated").GetBoolean());
            }

            using (var resp = await Http.GetAsync($"/api/chat/upload/folder?projectId={ProjectId}&prefix=NoSuchPrefix"))
            {
                Assert.Equal(System.Net.HttpStatusCode.OK, resp.StatusCode);
                using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
                Assert.Empty(doc.RootElement.GetProperty("files").EnumerateArray().ToList());
            }

            // 空前缀 = 列整个项目根（ResolveWithinProject 的「等于项目根」分支），必须 200 且能列出根下文件
            using (var resp = await Http.GetAsync($"/api/chat/upload/folder?projectId={ProjectId}&prefix="))
            {
                Assert.Equal(System.Net.HttpStatusCode.OK, resp.StatusCode);
                using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
                var paths = doc.RootElement.GetProperty("files").EnumerateArray()
                    .Select(f => f.GetProperty("path").GetString()!).ToList();
                _out.WriteLine($"空前缀共 {paths.Count} 条，含探针={paths.Contains("FolderProbe/sub/c.txt")}");
                Assert.Contains("FolderProbe/sub/c.txt", paths);
            }
        }
        finally
        {
            try { Directory.Delete(Path.Combine(ServerChatRoot, ProjectId.ToString(), "FolderProbe"), true); } catch { }
            CleanupCosPrefix($"QQCPA/Chat/{ProjectId}/FolderProbe/");
        }
    }

    [Fact(DisplayName = "TC-CHATAPI-03 盘符绝对路径被拒：exists 进 invalid，folder 与 files 端点 4xx 且不吐宿主机文件")]
    public async Task DriveRootedPaths_AreRejected_NoHostListing()
    {
        RequireServer();

        // exists：盘符路径必须进 invalid，不得成为聊天根之外的存在性预言机
        var payload = new
        {
            projectId = ProjectId,
            paths = new[] { "DriveProbe/none.txt", DriveRootedHosts, "C:foo" }
        };
        using (var resp = await Http.PostAsJsonAsync("/api/chat/upload/exists", payload))
        {
            resp.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            var existing = doc.RootElement.GetProperty("existing").EnumerateArray().Select(e => e.GetString()!).ToList();
            var invalid = doc.RootElement.GetProperty("invalid").EnumerateArray().Select(e => e.GetString()!).ToList();
            _out.WriteLine($"existing={string.Join(",", existing)} invalid={string.Join(",", invalid)}");

            Assert.Contains(DriveRootedHosts, invalid);
            Assert.Contains("C:foo", invalid);
            Assert.Empty(existing);
        }

        // folder：必须 4xx，绝不能回出宿主机目录清单
        using (var resp = await Http.GetAsync($"/api/chat/upload/folder?projectId={ProjectId}&prefix={DriveRootedHosts}"))
        {
            var body = await resp.Content.ReadAsStringAsync();
            _out.WriteLine($"folder status={(int)resp.StatusCode} body={body}");
            Assert.Equal(System.Net.HttpStatusCode.BadRequest, resp.StatusCode);
            Assert.DoesNotContain("hosts", body);
        }

        // 既有下载端点：同一路径同样必须 4xx（修复前会返回宿主机文件原文）
        using (var resp = await Http.GetAsync($"/api/chat/files/{ProjectId}/{DriveRootedHosts}"))
        {
            _out.WriteLine($"files status={(int)resp.StatusCode}");
            Assert.False(resp.IsSuccessStatusCode);
        }
    }

    [Fact(DisplayName = "TC-CHATAPI-04 穿越前缀返回 4xx 而非 5xx（与 /api/chat/files 行为一致）")]
    public async Task FolderEndpoint_TraversalPrefix_Returns4xx()
    {
        RequireServer();

        foreach (var prefix in new[] { "..", "%2e%2e%2f", "../", "a/../../b" })
        {
            using var resp = await Http.GetAsync($"/api/chat/upload/folder?projectId={ProjectId}&prefix={prefix}");
            _out.WriteLine($"prefix={prefix} status={(int)resp.StatusCode}");
            Assert.Equal(System.Net.HttpStatusCode.BadRequest, resp.StatusCode);
        }
    }

    [Fact(DisplayName = "TC-CHATAPI-05 exists 端点 20000 条上限：20000 通过，20001 返回 400")]
    public async Task ExistsEndpoint_EnforcesPathCap()
    {
        RequireServer();

        var atCap = new
        {
            projectId = ProjectId,
            paths = Enumerable.Range(0, 20000).Select(i => $"CapProbe/p{i}").ToArray()
        };
        using (var resp = await Http.PostAsJsonAsync("/api/chat/upload/exists", atCap))
        {
            _out.WriteLine($"20000 status={(int)resp.StatusCode}");
            Assert.Equal(System.Net.HttpStatusCode.OK, resp.StatusCode);
        }

        var overCap = new
        {
            projectId = ProjectId,
            paths = Enumerable.Range(0, 20001).Select(i => $"CapProbe/p{i}").ToArray()
        };
        using (var resp = await Http.PostAsJsonAsync("/api/chat/upload/exists", overCap))
        {
            _out.WriteLine($"20001 status={(int)resp.StatusCode}");
            Assert.Equal(System.Net.HttpStatusCode.BadRequest, resp.StatusCode);
        }
    }

    [Fact(DisplayName = "TC-CHATAPI-06 文件下载端点支持 Range：206 只回剩余字节")]
    public async Task FilesEndpoint_SupportsRange()
    {
        RequireServer();

        var dir = Path.Combine(ServerChatRoot, ProjectId.ToString(), "RangeProbe");
        var payload = new byte[5000];
        new Random(21).NextBytes(payload);
        await UploadViaEndpointAsync(ProjectId, "RangeProbe/r.bin", payload);

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get,
                $"/api/chat/files/{ProjectId}/RangeProbe/r.bin");
            req.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(2000, null);
            using var resp = await Http.SendAsync(req);
            _out.WriteLine($"range status={(int)resp.StatusCode}");

            // 端点未开 enableRangeProcessing 时这里会是 200 + 全量 5000 字节，
            // 客户端据此判定「服务端不支持续传」而走截断重写，功能降级但不写坏文件。
            Assert.Equal(System.Net.HttpStatusCode.PartialContent, resp.StatusCode);
            Assert.Equal(payload.Skip(2000).ToArray(), await resp.Content.ReadAsByteArrayAsync());
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
            CleanupCosPrefix($"QQCPA/Chat/{ProjectId}/RangeProbe/");
        }
    }

    /// <summary>服务端程序集定位（QQCPA.FileServer 未被 UITests 引用，改动用反射直调）。
    /// 必要性：/folder 端点的 max 硬编码 50000，构造 50001 个文件不现实，
    /// 只有直调 ListFiles(max) 才能在小 max 上真实验证 truncated 翻转。</summary>
    private static Type ServerServiceType()
    {
        var dll = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,
            @"..\..\..\..\QQCPA.FileServer\bin\Debug\net9.0\QQCPA.FileServer.dll"));
        Assert.True(File.Exists(dll), $"未找到服务端程序集：{dll}（先构建 QQCPA.FileServer）");
        return Assembly.LoadFrom(dll).GetType("QQCPA.FileServer.ChatUploadService", throwOnError: true)!;
    }

    private static System.Collections.ICollection FilesOf(object listResult) =>
        (System.Collections.ICollection)listResult.GetType().GetProperty("Files")!.GetValue(listResult)!;

    private static bool TruncatedOf(object listResult) =>
        (bool)listResult.GetType().GetProperty("Truncated")!.GetValue(listResult)!;

    [Fact(DisplayName = "TC-CHATAPI-06 ListFiles 小 max 下按 max 截断并置 truncated，越界前缀抛 ArgumentException")]
    public void ListFiles_TruncatesAtMax()
    {
        var type = ServerServiceType();
        var root = Path.Combine(Path.GetTempPath(), "qqcpa-trunc-" + Guid.NewGuid().ToString("N"));
        var probeDir = Path.Combine(root, ProjectId.ToString(), "TruncProbe");
        Directory.CreateDirectory(probeDir);
        for (var i = 0; i < 3; i++)
            File.WriteAllText(Path.Combine(probeDir, $"f{i}.txt"), new string('x', i + 1));
        File.WriteAllText(Path.Combine(root, ProjectId.ToString(), "root-level.txt"), "r");

        try
        {
            var svc = Activator.CreateInstance(type, new object[] { root })!;
            // 按参数类型精确取名：ChatUploadService 另有知识通道重载 ListFiles(string,int)，
            // 名字法 GetMethod("ListFiles") 会 AmbiguousMatchException（本次回归修复）。
            var listFiles = type.GetMethod("ListFiles", new[] { typeof(int), typeof(string), typeof(int) })!;
            Assert.NotNull(listFiles);

            var r2 = listFiles.Invoke(svc, new object[] { ProjectId, "TruncProbe", 2 })!;
            _out.WriteLine($"max=2 files={FilesOf(r2).Count} truncated={TruncatedOf(r2)}");
            Assert.Equal(2, FilesOf(r2).Count);
            Assert.True(TruncatedOf(r2));

            var r10 = listFiles.Invoke(svc, new object[] { ProjectId, "TruncProbe", 10 })!;
            _out.WriteLine($"max=10 files={FilesOf(r10).Count} truncated={TruncatedOf(r10)}");
            Assert.Equal(3, FilesOf(r10).Count);
            Assert.False(TruncatedOf(r10));

            // 前缀不存在：空清单，不抛异常
            var rNone = listFiles.Invoke(svc, new object[] { ProjectId, "NoSuchPrefix", 10 })!;
            Assert.Empty(FilesOf(rNone));

            // 空前缀：走「等于项目根」分支，列出整个项目根（3 个子目录内 + 1 个根下）
            var rRoot = listFiles.Invoke(svc, new object[] { ProjectId, "", 10 })!;
            _out.WriteLine($"prefix=\"\" files={FilesOf(rRoot).Count} truncated={TruncatedOf(rRoot)}");
            Assert.Equal(4, FilesOf(rRoot).Count);
            Assert.False(TruncatedOf(rRoot));

            // 越界前缀：抛 ArgumentException（端点已映射为 400）
            var escaped = Assert.Throws<TargetInvocationException>(
                () => listFiles.Invoke(svc, new object[] { ProjectId, "C:/Windows", 10 }));
            Assert.IsType<ArgumentException>(escaped.InnerException);
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { }
        }
    }

    [Fact(DisplayName = "TC-CHATAPI-07 uploadId 与改动前一致、客户端镜像规范化逐字对齐服务端")]
    public void UploadIdUnchanged_AndClientSanitizeMirrorsServer()
    {
        var type = ServerServiceType();

        // 独立 sha256 常量：普通相对路径的 uploadId 必须与改动前一致，否则在途续传状态失配
        // 按参数类型精确取名：另有知识通道重载 ComputeUploadId(string,string,long)，
        // 名字法 GetMethod("ComputeUploadId") 会 AmbiguousMatchException（本次回归修复）。
        var compute = type.GetMethod("ComputeUploadId", new[] { typeof(int), typeof(string), typeof(long) })!;
        Assert.NotNull(compute);
        Assert.Equal("4e18e4273f78ccbdce939237b7af01ab",
            compute.Invoke(null, new object[] { 52987, "FolderProbe/sub/c.txt", 3L }));
        Assert.Equal("4e18e4273f78ccbdce939237b7af01ab",
            ChatFileService.ComputeUploadId(52987, "FolderProbe/sub/c.txt", 3));
        Assert.Equal("c4762a27fc7f5065bb8fb4d7cdd0aed7", ChatFileService.ComputeUploadId(52987, "a.txt", 1));

        // 客户端镜像的规范化必须与服务端逐字一致：合法输入同值，非法输入同样拒绝
        var serverSanitize = type.GetMethod("SanitizeRelativePath")!;
        var clientSanitize = typeof(ChatFileService)
            .GetMethod("SanitizeRelativePath", BindingFlags.NonPublic | BindingFlags.Static)!;

        foreach (var raw in new[] { "a.txt", "FolderProbe/sub/c.txt", @"FolderProbe\sub\c.txt", "./a//b/./c.txt", "   " })
            Assert.Equal(serverSanitize.Invoke(null, new object[] { raw }),
                clientSanitize.Invoke(null, new object[] { raw }));

        foreach (var raw in new[] { "C:/Windows/win.ini", "c:foo", "../x", @"..\x", "a/../../b",
                     "a\u0000b", new string('a', 40000) })
        {
            Assert.Throws<TargetInvocationException>(() => serverSanitize.Invoke(null, new object[] { raw }));
            Assert.Throws<TargetInvocationException>(() => clientSanitize.Invoke(null, new object[] { raw }));
        }
    }

    [Fact(DisplayName = "TC-CHATAPI-08 不可解析路径（NUL/超长）降级为 invalid：仍 200，同批好路径照样被认出")]
    public async Task ExistsEndpoint_UnresolvablePaths_DegradeToInvalid()
    {
        RequireServer();

        var dir = Path.Combine(ServerChatRoot, ProjectId.ToString(), "ReReviewProbe");
        await UploadViaEndpointAsync(ProjectId, "ReReviewProbe/ok.txt", "ok"u8.ToArray());

        try
        {
            var longPath = new string('a', 40000);
            var payload = new
            {
                projectId = ProjectId,
                paths = new[] { "ReReviewProbe/ok.txt", "a\u0000b", longPath }
            };
            using var resp = await Http.PostAsJsonAsync("/api/chat/upload/exists", payload);
            _out.WriteLine($"status={(int)resp.StatusCode}");
            resp.EnsureSuccessStatusCode(); // 关键：整批不得 400/500，否则客户端 EnsureSuccessStatusCode 抛异常、续传整批卡死

            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            var existing = doc.RootElement.GetProperty("existing").EnumerateArray().Select(e => e.GetString()!).ToList();
            var invalid = doc.RootElement.GetProperty("invalid").EnumerateArray().Select(e => e.GetString()!).ToList();
            _out.WriteLine($"existing={string.Join(",", existing)} invalidCount={invalid.Count}");

            Assert.Equal(new[] { "ReReviewProbe/ok.txt" }, existing);
            Assert.Contains("a\u0000b", invalid);
            Assert.Contains(longPath, invalid);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
            CleanupCosPrefix($"QQCPA/Chat/{ProjectId}/ReReviewProbe/");
        }
    }
}
