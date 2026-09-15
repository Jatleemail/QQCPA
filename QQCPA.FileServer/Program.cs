using FubarDev.FtpServer;
using FubarDev.FtpServer.AccountManagement;
using FubarDev.FtpServer.FileSystem.DotNet;
using Microsoft.AspNetCore.Http;
using QQCPA.FileServer;

var builder = WebApplication.CreateBuilder(args);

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
builder.Services.AddSingleton(new ChatUploadService(chatRoot));

var app = builder.Build();
app.UseCors();

// 健康检查（探活）
app.MapGet("/healthz", () => Results.Ok(new { status = "ok" }));

// ---- 分块上传/下载端点 ----
app.MapPost("/api/chat/upload/init", (ChatUploadInitRequest req, ChatUploadService svc) =>
{
    try
    {
        return Results.Ok(svc.Init(req.ProjectId, req.RelativePath, req.TotalSize));
    }
    catch (ArgumentException)
    {
        return Results.BadRequest("非法相对路径");
    }
});

app.MapGet("/api/chat/upload/status", (string uploadId, ChatUploadService svc) =>
{
    try
    {
        var tempSize = svc.GetTempSize(uploadId);
        return Results.Ok(new { uploadId, tempSize });
    }
    catch (ArgumentException)
    {
        return Results.BadRequest("非法 uploadId");
    }
});

app.MapPost("/api/chat/upload/chunk", async (HttpRequest request, ChatUploadService svc) =>
{
    var uploadId = request.Query["uploadId"].ToString();
    if (!long.TryParse(request.Query["offset"], out var offset) || string.IsNullOrEmpty(uploadId))
        return Results.BadRequest("uploadId 与 offset 必填");
    try
    {
        var received = await svc.AppendChunkAsync(uploadId, offset, request.Body);
        return Results.Ok(new { received });
    }
    catch (FileNotFoundException)
    {
        return Results.NotFound("分片不存在，请先 init");
    }
    catch (InvalidOperationException ex)
    {
        return Results.Conflict(new { current = long.Parse(ex.Message) });
    }
    catch (ArgumentException)
    {
        return Results.BadRequest("非法 uploadId");
    }
});

app.MapPost("/api/chat/upload/complete", (ChatUploadCompleteRequest req, ChatUploadService svc) =>
{
    try
    {
        var result = svc.Complete(req.UploadId, req.ProjectId, req.RelativePath, req.TotalSize);
        return Results.Ok(result);
    }
    catch (FileNotFoundException)
    {
        return Results.NotFound("未找到分片文件");
    }
    catch (InvalidDataException ex)
    {
        return Results.BadRequest(ex.Message);
    }
    catch (ArgumentException)
    {
        return Results.BadRequest("非法 uploadId 或相对路径");
    }
});

app.MapGet("/api/chat/files/{projectId}/{**path}", (int projectId, string path, ChatUploadService svc) =>
{
    try
    {
        var rel = ChatUploadService.SanitizeRelativePath(path);
        var fullPath = svc.GetFileFullPath(projectId, rel);
        if (!File.Exists(fullPath))
            return Results.NotFound();
        // enableRangeProcessing：文件夹断点续传的前提。关掉它 Range 请求会被忽略、
        // 一律回 200 全量，客户端只能退化成整文件重下（半截文件仍不会写坏，但续传失效）。
        return Results.File(fullPath, "application/octet-stream", Path.GetFileName(rel),
            enableRangeProcessing: true);
    }
    catch (ArgumentException)
    {
        return Results.BadRequest("非法相对路径");
    }
});

app.MapPost("/api/chat/upload/exists", (ChatUploadExistsRequest req, ChatUploadService svc) =>
{
    if (req.Paths is null || req.Paths.Count == 0)
        return Results.Ok(new ChatExistsResult(Array.Empty<string>(), Array.Empty<string>()));
    if (req.Paths.Count > 20000)
        return Results.BadRequest("paths 超过 20000 条");
    try
    {
        return Results.Ok(svc.GetExisting(req.ProjectId, req.Paths));
    }
    catch (ArgumentException)
    {
        return Results.BadRequest("非法路径");
    }
});

app.MapGet("/api/chat/upload/folder", (int projectId, string? prefix, ChatUploadService svc) =>
{
    try
    {
        return Results.Ok(svc.ListFiles(projectId, prefix ?? "", 50000));
    }
    catch (ArgumentException)
    {
        return Results.BadRequest("非法相对路径");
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

await app.RunAsync();
