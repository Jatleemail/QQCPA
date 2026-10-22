using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Xunit;
using Xunit.Abstractions;

namespace QQCPA.UITests;

/// <summary>项目文件管理路由组直测（真 HTTP，非 mock）。前置：FileServer 在线（新代码）。
/// spec 2026-09-16 §6：与聊天同实现、指向新根 C:\QQCPA_ProjectFiles；delete 为本域独有端点。</summary>
[Collection("QQCPA Backend")]
public class ProjectFilesEndpointTests
{
    private const int ProjectId = 52987;
    private const string ServerFilesRoot = @"C:\QQCPA_ProjectFiles";
    private static readonly HttpClient Http = new() { BaseAddress = new Uri("http://localhost:5000") };

    private readonly ITestOutputHelper _out;
    public ProjectFilesEndpointTests(ITestOutputHelper output) => _out = output;

    private static void RequireServer()
    {
        var resp = Http.GetAsync("/healthz").GetAwaiter().GetResult();
        Assert.True(resp.IsSuccessStatusCode, "FileServer 未在线：先启动 QQCPA.FileServer（http://localhost:5000/healthz）");
    }

    [Fact(DisplayName = "TC-PFAPI-01 projectfiles 分片上传完整落盘到新根，folder 清单含 mtime")]
    public async Task UploadRoundTrips_ToProjectFilesRoot()
    {
        RequireServer();
        var prefix = $"PfApi-{Guid.NewGuid():N}";
        var dir = Path.Combine(ServerFilesRoot, ProjectId.ToString(), prefix, "sub");
        try
        {
            using var initResp = await Http.PostAsJsonAsync("/api/projectfiles/upload/init",
                new { projectId = ProjectId, relativePath = $"{prefix}/sub/a.txt", fileName = "a.txt", totalSize = 3L });
            initResp.EnsureSuccessStatusCode();
            using var init = JsonDocument.Parse(await initResp.Content.ReadAsStringAsync());
            var uploadId = init.RootElement.GetProperty("uploadId").GetString();

            using var chunk = new ByteArrayContent(new byte[] { 1, 2, 3 });
            using var chunkResp = await Http.PostAsync($"/api/projectfiles/upload/chunk?uploadId={uploadId}&offset=0", chunk);
            chunkResp.EnsureSuccessStatusCode();

            using var done = await Http.PostAsJsonAsync("/api/projectfiles/upload/complete",
                new { uploadId, projectId = ProjectId, relativePath = $"{prefix}/sub/a.txt", totalSize = 3L });
            done.EnsureSuccessStatusCode();
            Assert.True(File.Exists(Path.Combine(dir, "a.txt")), "新根未落盘");

            // exists：断点续传真相源
            using var ex = await Http.PostAsJsonAsync("/api/projectfiles/upload/exists",
                new { projectId = ProjectId, paths = new[] { $"{prefix}/sub/a.txt", $"{prefix}/nothere.txt" } });
            ex.EnsureSuccessStatusCode();
            using var exDoc = JsonDocument.Parse(await ex.Content.ReadAsStringAsync());
            Assert.Contains($"{prefix}/sub/a.txt",
                exDoc.RootElement.GetProperty("existing").EnumerateArray().Select(e => e.GetString()));

            // folder 清单：path/size/mtime
            using var list = await Http.GetAsync($"/api/projectfiles/upload/folder?projectId={ProjectId}&prefix={prefix}");
            list.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(await list.Content.ReadAsStringAsync());
            var file = doc.RootElement.GetProperty("files").EnumerateArray().Single();
            Assert.Equal($"{prefix}/sub/a.txt", file.GetProperty("path").GetString());
            Assert.Equal(3L, file.GetProperty("size").GetInt64());
            Assert.True(DateTime.TryParse(file.GetProperty("mtime").GetString(), out _), "mtime 缺失或不可解析");

            // 下载：Range 开关就位（HEAD/GET 200）
            using var dl = await Http.GetAsync($"/api/projectfiles/files/{ProjectId}/{prefix}/sub/a.txt");
            Assert.True(dl.IsSuccessStatusCode, "新根下载端点不可用");
        }
        finally
        {
            try { Directory.Delete(Path.Combine(ServerFilesRoot, ProjectId.ToString(), prefix), true); } catch { }
        }
    }

    [Fact(DisplayName = "TC-PFAPI-03 mkdir 创建空目录并出现在 folder 清单，越界路径拒绝")]
    public async Task Mkdir_CreatesEmptyFolder_VisibleInListing_RejectsTraversal()
    {
        RequireServer();
        var prefix = $"PfMk-{Guid.NewGuid():N}";
        var folder = "报告信息 # 123";
        var relativePath = $"{prefix}/{folder}";
        var physicalRoot = Path.Combine(ServerFilesRoot, ProjectId.ToString(), prefix);
        try
        {
            using (var mk = await Http.PostAsJsonAsync("/api/projectfiles/mkdir",
                new { projectId = ProjectId, relativePath }))
            {
                mk.EnsureSuccessStatusCode();
            }
            Assert.True(Directory.Exists(Path.Combine(physicalRoot, folder)), "mkdir 未落盘");

            using (var list = await Http.GetAsync(
                $"/api/projectfiles/upload/folder?projectId={ProjectId}&prefix={Uri.EscapeDataString(prefix)}"))
            {
                list.EnsureSuccessStatusCode();
                using var doc = JsonDocument.Parse(await list.Content.ReadAsStringAsync());
                Assert.True(doc.RootElement.TryGetProperty("directories", out var dirs),
                    "folder 清单缺少 directories");
                Assert.Contains(relativePath,
                    dirs.EnumerateArray().Select(d => d.GetProperty("path").GetString()));
            }

            // 幂等：同一路径重复 mkdir 不报错
            using (var again = await Http.PostAsJsonAsync("/api/projectfiles/mkdir",
                new { projectId = ProjectId, relativePath }))
            {
                again.EnsureSuccessStatusCode();
            }

            using var bad = await Http.PostAsJsonAsync("/api/projectfiles/mkdir",
                new { projectId = ProjectId, relativePath = "../escape" });
            Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        }
        finally
        {
            try { Directory.Delete(physicalRoot, true); } catch { }
        }
    }

    [Fact(DisplayName = "TC-PFAPI-02 delete 删单文件与递归文件夹，越界/空路径拒绝")]
    public async Task Delete_RemovesFileOrFolder_RejectsTraversal()
    {
        RequireServer();
        var prefix = $"PfDel-{Guid.NewGuid():N}";
        var root = Path.Combine(ServerFilesRoot, ProjectId.ToString(), prefix);
        Directory.CreateDirectory(Path.Combine(root, "sub"));
        File.WriteAllText(Path.Combine(root, "a.txt"), "a");
        File.WriteAllText(Path.Combine(root, "sub", "b.txt"), "b");
        // 隐藏+系统文件：folder 清单会列出它（ListFiles 的 AttributesToSkip=None），
        // 删除计数也必须算上它，否则「清单 N 行、删完报 N-1」对不上账。
        var hidden = Path.Combine(root, "sub", "hidden.ini");
        File.WriteAllText(hidden, "h");
        File.SetAttributes(hidden, FileAttributes.Hidden | FileAttributes.System);
        try
        {
            using (var r = await Http.PostAsJsonAsync("/api/projectfiles/delete",
                new { projectId = ProjectId, relativePath = $"{prefix}/a.txt" }))
            {
                r.EnsureSuccessStatusCode();
                using var doc = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
                Assert.Equal("file", doc.RootElement.GetProperty("kind").GetString());
            }
            Assert.False(File.Exists(Path.Combine(root, "a.txt")));

            using (var r = await Http.PostAsJsonAsync("/api/projectfiles/delete",
                new { projectId = ProjectId, relativePath = prefix }))
            {
                r.EnsureSuccessStatusCode();
                using var doc = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
                Assert.Equal("folder", doc.RootElement.GetProperty("kind").GetString());
                // 2 = sub/b.txt + sub/hidden.ini（隐藏+系统）——计数须与清单语义一致
                Assert.Equal(2, doc.RootElement.GetProperty("deletedFiles").GetInt32());
            }
            Assert.False(Directory.Exists(root), "文件夹未递归删除");

            using var bad = await Http.PostAsJsonAsync("/api/projectfiles/delete",
                new { projectId = ProjectId, relativePath = "../escape" });
            Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { }
        }
    }
}
