using FubarDev.FtpServer;
using FubarDev.FtpServer.AccountManagement;
using FubarDev.FtpServer.FileSystem.DotNet;
using Microsoft.AspNetCore.Http;
using QQCPA.FileServer;

var builder = WebApplication.CreateBuilder(args);

// 本地覆盖配置（含钉钉 ClientSecret，不入库）：默认加载器已在 appsettings.json 之后，
// 此处再叠加更高优先级的 appsettings.local.json（缺失时忽略）
builder.Configuration.AddJsonFile("appsettings.local.json", optional: true, reloadOnChange: false);

// ---- FTP 服务（配置与原 Generic Host 版本一致） ----
var ftpUser = builder.Configuration.GetValue<string>("FtpServer:Username") ?? "qqcpa";
var ftpPass = builder.Configuration.GetValue<string>("FtpServer:Password") ?? "qqcpa123";
var ftpRoot = builder.Configuration.GetValue<string>("FtpServer:RootPath") ?? "C:\\QQCPA_Files";
var ftpPort = builder.Configuration.GetValue<int>("FtpServer:Port", 21);

builder.Services.AddSingleton<IMembershipProvider>(_ => new CustomMembershipProvider(ftpUser, ftpPass));
builder.Services.Configure<DotNetFileSystemOptions>(opt => opt.RootPath = ftpRoot);
builder.Services.AddFtpServer(sb => sb.UseDotNetFileSystem());
builder.Services.Configure<FtpServerOptions>(opt =>
{
    opt.ServerAddress = "0.0.0.0";
    opt.Port = ftpPort;
});

// ---- HTTP + SignalR ----
builder.WebHost.UseUrls("http://0.0.0.0:5000");
builder.Services.AddSignalR();
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .AllowAnyHeader().AllowAnyMethod()
    .SetIsOriginAllowed(_ => true)
    .AllowCredentials()));

var chatRoot = builder.Configuration.GetValue<string>("Chat:RootPath") ?? "C:\\QQCPA_ChatFiles";
Directory.CreateDirectory(chatRoot);

// ---- COS（spec 2026-11-22）：主存储，密钥只在 appsettings.local.json ----
var cosBucket = builder.Configuration.GetValue<string>("Cos:Bucket") ?? "qqcpa-1253429497";
var cosRegion = builder.Configuration.GetValue<string>("Cos:Region") ?? "ap-beijing";
var cosSecretId = builder.Configuration.GetValue<string>("Cos:SecretId");
var cosSecretKey = builder.Configuration.GetValue<string>("Cos:SecretKey");
if (string.IsNullOrEmpty(cosSecretId) || string.IsNullOrEmpty(cosSecretKey))
    throw new InvalidOperationException("COS 密钥未配置：请在 QQCPA.FileServer/appsettings.local.json 填写 Cos:SecretId/SecretKey");
var cosStorage = new CosStorageService(cosBucket, cosRegion, cosSecretId, cosSecretKey);

var chatSvc = new ChatUploadService(chatRoot, cosStorage, "QQCPA/Chat");
builder.Services.AddSingleton(chatSvc);

// 项目文件管理：与聊天同机制、不同物理根（spec 2026-09-16 §5.1/§6）
var projectFilesRoot = builder.Configuration.GetValue<string>("ProjectFiles:RootPath") ?? "C:\\QQCPA_ProjectFiles";
Directory.CreateDirectory(projectFilesRoot);
var projectSvc = new ChatUploadService(projectFilesRoot, cosStorage, "QQCPA/ProjectFiles");

// 知识库 HTTP 通道（spec 2026-10-04 §5）：物理根与 FTP 同树，默认即 FTP 根；
// COS 基键为 QQCPA（rel 本身以 Knowledge/… 开头）
var knowledgeRoot = builder.Configuration.GetValue<string>("Knowledge:RootPath") ?? ftpRoot;
var knowledgeSvc = new ChatUploadService(knowledgeRoot, cosStorage, "QQCPA");

// 钉钉代理（token 缓存单例；凭证来自 DingTalk:* 配置，secret 只在 appsettings.local.json）
builder.Services.AddSingleton(sp => new DingTalkApi(sp.GetRequiredService<IConfiguration>()));

var app = builder.Build();
app.UseCors();

// 健康检查（探活）
app.MapGet("/healthz", () => Results.Ok(new { status = "ok" }));

// ---- 分块上传/下载端点：聊天与项目文件两组同实现、各自根（spec §6） ----
MapFileTransferEndpoints(app, "api/chat", chatSvc);
MapFileTransferEndpoints(app, "api/projectfiles", projectSvc);
MapKnowledgeEndpoints(app, knowledgeSvc);

// 项目文件管理独有：删除（聊天域不做删除）
app.MapPost("/api/projectfiles/delete", (ProjectFilesDeleteRequest req) =>
{
    try { return Results.Ok(projectSvc.Delete(req.ProjectId, req.RelativePath)); }
    catch (ArgumentException) { return Results.BadRequest("非法相对路径"); }
});

// 项目文件管理独有：新建目录（报告/修改文件夹通知的落点；空目录也要能在面板中显示）
app.MapPost("/api/projectfiles/mkdir", (ProjectFilesMkdirRequest req) =>
{
    try { return Results.Ok(new { path = projectSvc.CreateDirectory(req.ProjectId, req.RelativePath) }); }
    catch (ArgumentException) { return Results.BadRequest("非法相对路径"); }
});

// ---- 钉钉代理端点：客户端（后续任务）按此响应格式解析 ----
// 通讯录：{ "users": [ { "userId", "name", "deptNames" } ] }
app.MapGet("/api/dingtalk/contacts", async (DingTalkApi dingTalk) =>
{
    try
    {
        return Results.Ok(new { users = await dingTalk.GetContactsAsync() });
    }
    catch (Exception ex)
    {
        return Results.Json(new { error = ex.Message }, statusCode: StatusCodes.Status502BadGateway);
    }
});

// 机器人批量提醒：body { "userIds": [], "content": "" } → { "ok", "error" }
// 失败也返回 200 + ok=false：让客户端记日志而非触发重试风暴
app.MapPost("/api/dingtalk/robot/send", async (DingTalkRobotSendRequest req, DingTalkApi dingTalk) =>
{
    try
    {
        return Results.Ok(await dingTalk.SendRobotAsync(
            req.UserIds ?? Array.Empty<string>(), req.Content ?? ""));
    }
    catch (Exception ex)
    {
        return Results.Ok(new DingTalkSendResult(false, ex.Message));
    }
});

// ---- 项目群聊实时推送 Hub ----
app.MapHub<ProjectChatHub>("/chatHub");

// 创建 FTP 知识库基础目录（对齐老系统）
Directory.CreateDirectory(Path.Combine(ftpRoot, "Knowledge", "File", "ServiceSystem"));

// ---- 启动 FTP（FubarDev 不随宿主自动监听，需显式 StartAsync） ----
var ftpServerHost = app.Services.GetRequiredService<IFtpServerHost>();
await ftpServerHost.StartAsync(CancellationToken.None);
Console.WriteLine($"FTP server listening on port {ftpPort}.");
Console.WriteLine($"Chat HTTP server listening on http://0.0.0.0:5000 (root: {chatRoot})");
Console.WriteLine($"Knowledge HTTP endpoints at /api/knowledge/* (root: {knowledgeRoot})");

await app.RunAsync();

/// <summary>聊天与项目文件两组端点的共享映射（同一实现、不同根与路由前缀）。</summary>
static void MapFileTransferEndpoints(IEndpointRouteBuilder endpoints, string apiPrefix, ChatUploadService svc)
{
    endpoints.MapPost($"/{apiPrefix}/upload/init", (ChatUploadInitRequest req) =>
    {
        try { return Results.Ok(svc.Init(req.ProjectId, req.RelativePath, req.TotalSize)); }
        catch (ArgumentException) { return Results.BadRequest("非法相对路径"); }
    });

    endpoints.MapGet($"/{apiPrefix}/upload/status", (string uploadId) =>
    {
        try { return Results.Ok(new { uploadId, tempSize = svc.GetTempSize(uploadId) }); }
        catch (ArgumentException) { return Results.BadRequest("非法 uploadId"); }
    });

    endpoints.MapPost($"/{apiPrefix}/upload/chunk", async (HttpRequest request) =>
    {
        var uploadId = request.Query["uploadId"].ToString();
        if (!long.TryParse(request.Query["offset"], out var offset) || string.IsNullOrEmpty(uploadId))
            return Results.BadRequest("uploadId 与 offset 必填");
        try
        {
            var received = await svc.AppendChunkAsync(uploadId, offset, request.Body);
            return Results.Ok(new { received });
        }
        catch (FileNotFoundException) { return Results.NotFound("分片不存在，请先 init"); }
        catch (InvalidOperationException ex) { return Results.Conflict(new { current = long.Parse(ex.Message) }); }
        catch (ArgumentException) { return Results.BadRequest("非法 uploadId"); }
    });

    endpoints.MapPost($"/{apiPrefix}/upload/complete", (ChatUploadCompleteRequest req) =>
    {
        try { return Results.Ok(svc.Complete(req.UploadId, req.ProjectId, req.RelativePath, req.TotalSize)); }
        catch (FileNotFoundException) { return Results.NotFound("未找到分片文件"); }
        catch (InvalidDataException ex) { return Results.BadRequest(ex.Message); }
        catch (ArgumentException) { return Results.BadRequest("非法 uploadId 或相对路径"); }
    });

    endpoints.MapGet($"/{apiPrefix}/files/{{projectId}}/{{**path}}", (int projectId, string path) =>
    {
        try
        {
            var rel = ChatUploadService.SanitizeRelativePath(path);
            var fullPath = svc.GetFileFullPath(projectId, rel);
            if (!File.Exists(fullPath)) return Results.NotFound();
            // enableRangeProcessing：断点续传的前提（chat spec §14.7），两组端点同样开启
            return Results.File(fullPath, "application/octet-stream", Path.GetFileName(rel),
                enableRangeProcessing: true);
        }
        catch (ArgumentException) { return Results.BadRequest("非法相对路径"); }
    });

    endpoints.MapPost($"/{apiPrefix}/upload/exists", async (ChatUploadExistsRequest req) =>
    {
        if (req.Paths is null || req.Paths.Count == 0)
            return Results.Ok(new ChatExistsResult(Array.Empty<string>(), Array.Empty<string>()));
        if (req.Paths.Count > 20000) return Results.BadRequest("paths 超过 20000 条");
        try { return Results.Ok(await svc.GetExistingAsync(req.ProjectId, req.Paths)); }
        catch (ArgumentException) { return Results.BadRequest("非法路径"); }
    });

    endpoints.MapGet($"/{apiPrefix}/upload/folder", (int projectId, string? prefix) =>
    {
        try { return Results.Ok(svc.ListFiles(projectId, prefix ?? "", 50000)); }
        catch (ArgumentException) { return Results.BadRequest("非法相对路径"); }
    });
}

/// <summary>知识库端点（spec 2026-10-04 §5）：无 projectId 维度，相对路径直接相对知识库根。</summary>
static void MapKnowledgeEndpoints(IEndpointRouteBuilder endpoints, ChatUploadService svc)
{
    endpoints.MapPost("/api/knowledge/upload/init", (KnowledgeUploadInitRequest req) =>
    {
        try { return Results.Ok(svc.Init(req.RelativePath, req.TotalSize)); }
        catch (ArgumentException) { return Results.BadRequest("非法相对路径"); }
    });

    endpoints.MapGet("/api/knowledge/upload/status", (string uploadId) =>
    {
        try { return Results.Ok(new { uploadId, tempSize = svc.GetTempSize(uploadId) }); }
        catch (ArgumentException) { return Results.BadRequest("非法 uploadId"); }
    });

    endpoints.MapPost("/api/knowledge/upload/chunk", async (HttpRequest request) =>
    {
        var uploadId = request.Query["uploadId"].ToString();
        if (!long.TryParse(request.Query["offset"], out var offset) || string.IsNullOrEmpty(uploadId))
            return Results.BadRequest("uploadId 与 offset 必填");
        try
        {
            var received = await svc.AppendChunkAsync(uploadId, offset, request.Body);
            return Results.Ok(new { received });
        }
        catch (FileNotFoundException) { return Results.NotFound("分片不存在，请先 init"); }
        catch (InvalidOperationException ex) { return Results.Conflict(new { current = long.Parse(ex.Message) }); }
        catch (ArgumentException) { return Results.BadRequest("非法 uploadId"); }
    });

    endpoints.MapPost("/api/knowledge/upload/complete", (KnowledgeUploadCompleteRequest req) =>
    {
        try { return Results.Ok(svc.Complete(req.UploadId, req.RelativePath, req.TotalSize)); }
        catch (FileNotFoundException) { return Results.NotFound("未找到分片文件"); }
        catch (InvalidDataException ex) { return Results.BadRequest(ex.Message); }
        catch (ArgumentException) { return Results.BadRequest("非法 uploadId 或相对路径"); }
    });

    endpoints.MapGet("/api/knowledge/files/{**path}", (string path) =>
    {
        try
        {
            var rel = ChatUploadService.SanitizeRelativePath(path);
            var fullPath = svc.GetFileFullPath(rel);
            if (!File.Exists(fullPath)) return Results.NotFound();
            return Results.File(fullPath, "application/octet-stream", Path.GetFileName(rel),
                enableRangeProcessing: true);
        }
        catch (ArgumentException) { return Results.BadRequest("非法相对路径"); }
    });

    endpoints.MapPost("/api/knowledge/upload/exists", async (KnowledgeUploadExistsRequest req) =>
    {
        if (req.Paths is null || req.Paths.Count == 0)
            return Results.Ok(new ChatExistsResult(Array.Empty<string>(), Array.Empty<string>()));
        if (req.Paths.Count > 20000) return Results.BadRequest("paths 超过 20000 条");
        try { return Results.Ok(await svc.GetExistingAsync(req.Paths)); }
        catch (ArgumentException) { return Results.BadRequest("非法路径"); }
    });

    endpoints.MapGet("/api/knowledge/upload/folder", (string? prefix) =>
    {
        try { return Results.Ok(svc.ListFiles(prefix ?? "", 50000)); }
        catch (ArgumentException) { return Results.BadRequest("非法相对路径"); }
    });
}
