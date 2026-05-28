using FubarDev.FtpServer;
using FubarDev.FtpServer.FileSystem.DotNet;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using System.IO;

var builder = Host.CreateDefaultBuilder(args);
builder.ConfigureServices((ctx, services) =>
{
    services.Configure<FtpServerOptions>(ctx.Configuration.GetSection("FtpServer"));
    services.AddFtpServer(builder => builder
        .UseDotNetFileSystem()
        .EnableAnonymousAuthentication());
});

var host = builder.Build();

var cfg = host.Services.GetRequiredService<IConfiguration>();
var ftpPort = cfg.GetValue<int>("FtpServer:Port", 21);
var rootPath = cfg.GetValue<string>("FtpServer:RootPath", "D:\\QQCPA_Files")!;
if (!Directory.Exists(rootPath))
    Directory.CreateDirectory(rootPath);

Console.WriteLine($"QQCPA FTP Server starting on port {ftpPort}...");
Console.WriteLine($"Root directory: {rootPath}");
await host.RunAsync();
