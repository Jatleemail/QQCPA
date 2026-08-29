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

// 创建 FTP 知识库基础目录（对齐老系统）
Directory.CreateDirectory(Path.Combine(ftpRoot, "Knowledge", "File", "ServiceSystem"));

// ---- 启动 FTP（FubarDev 不随宿主自动监听，需显式 StartAsync） ----
var ftpServerHost = app.Services.GetRequiredService<IFtpServerHost>();
await ftpServerHost.StartAsync(CancellationToken.None);
Console.WriteLine($"FTP server listening on port {ftpPort}.");
Console.WriteLine($"Chat HTTP server listening on http://0.0.0.0:5000 (root: {chatRoot})");

await app.RunAsync();
