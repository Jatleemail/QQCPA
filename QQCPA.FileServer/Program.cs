using FubarDev.FtpServer;
using FubarDev.FtpServer.AccountManagement;
using FubarDev.FtpServer.FileSystem.DotNet;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using QQCPA.FileServer;

var builder = Host.CreateDefaultBuilder(args);
builder.ConfigureServices((ctx, services) =>
{
    var ftpUser = ctx.Configuration.GetValue<string>("FtpServer:Username") ?? "qqcpa";
    var ftpPass = ctx.Configuration.GetValue<string>("FtpServer:Password") ?? "qqcpa123";
    var rootPath = ctx.Configuration.GetValue<string>("FtpServer:RootPath") ?? "C:\\QQCPA_Files";

    // 账号密码认证：与 QQCPA 客户端 FileService 的 FTP 凭据一致
    services.AddSingleton<IMembershipProvider>(_ => new CustomMembershipProvider(ftpUser, ftpPass));

    services.Configure<DotNetFileSystemOptions>(opt => opt.RootPath = rootPath);

    services.AddFtpServer(sb => sb
        .UseDotNetFileSystem());

    services.Configure<FtpServerOptions>(opt =>
    {
        opt.ServerAddress = "0.0.0.0";
        opt.Port = ctx.Configuration.GetValue<int>("FtpServer:Port", 21);
    });
});

var host = builder.Build();

var cfg = host.Services.GetRequiredService<IConfiguration>();
var ftpPort = cfg.GetValue<int>("FtpServer:Port", 21);
var root = cfg.GetValue<string>("FtpServer:RootPath", "C:\\QQCPA_Files")!;

// 创建 FTP 根目录及知识库基础目录，对齐老系统结构
var baseDir = System.IO.Path.Combine(root, "Knowledge", "File", "ServiceSystem");
if (!Directory.Exists(baseDir))
    Directory.CreateDirectory(baseDir);

Console.WriteLine($"QQCPA FTP Server starting on port {ftpPort}...");
Console.WriteLine($"Root directory: {root}");
Console.WriteLine($"Auth: account-based (anonymous disabled)");

// 显式启动 FTP 服务（FubarDev 的 IFtpServerHost 不会随 Generic Host 自动监听）
var ftpServerHost = host.Services.GetRequiredService<IFtpServerHost>();
await ftpServerHost.StartAsync(CancellationToken.None);
Console.WriteLine($"FTP server is listening on port {ftpPort}.");

await host.RunAsync();
