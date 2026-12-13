using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using QQCPA.Server.Components;
using QQCPA.Server.Data;
using QQCPA.Server.Services.Auth;

var builder = WebApplication.CreateBuilder(args);

// 服务器上以 Windows 服务宿主（部署 152.136.255.177）；本地交互运行无影响。
builder.Host.UseWindowsService();

// 本地机密与公网基址（gitignored）；默认配置提供者不会加载它，需显式加入。
builder.Configuration.AddJsonFile("appsettings.local.json", optional: true, reloadOnChange: true);

var devAuthEnabled = builder.Configuration.GetValue<bool>("DevAuth:Enabled");
if (devAuthEnabled && !builder.Environment.IsDevelopment())
    throw new InvalidOperationException("DevAuth 只能在 Development 环境启用（生产环境拒绝启动）。");

// Razor Components（InteractiveServer）
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddDevExpressBlazor(options =>
{
    options.SizeMode = DevExpress.Blazor.SizeMode.Medium;
});

// 共享库（DB-first，只读映射 + 业务写入；不跑迁移）
builder.Services.AddDbContext<SageLightDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("SageLight")));

// 认证与授权
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/login";
        options.LogoutPath = "/auth/logout";
        options.AccessDeniedPath = "/no-access";
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
        options.Cookie.Name = "QQCPA.Server.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
    });
builder.Services.AddAuthorization();
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddHttpContextAccessor();

// 钉钉与登录服务
builder.Services.AddDataProtection();
builder.Services.AddSingleton<DingTalkApiClient>();
builder.Services.AddSingleton<BindTokenService>();
builder.Services.AddScoped<LoginService>();
builder.Services.AddScoped<UserBinder>();
builder.Services.AddScoped<AuditLogService>();
builder.Services.AddScoped<QQCPA.Server.Features.UC002_CustomerList.CustomerListQuery>();
builder.Services.AddScoped<QQCPA.Server.Features.UC003_CustomerEdit.CustomerEditService>();
builder.Services.AddScoped<QQCPA.Server.Features.UC004_CustomerDelete.CustomerDeleteService>();
builder.Services.AddScoped<QQCPA.Server.Features.UC005_Channel.ChannelService>();
builder.Services.AddScoped<QQCPA.Server.Features.UC006_ProjectList.ProjectListQuery>();
builder.Services.AddScoped<QQCPA.Server.Features.UC007_ProjectEdit.ProjectEditService>();
builder.Services.AddScoped<QQCPA.Server.Features.UC008_ProjectDelete.ProjectDeleteService>();
builder.Services.AddScoped<QQCPA.Server.Features.UC009_ReportList.ReportListQuery>();
builder.Services.AddScoped<QQCPA.Server.Features.UC010_ReportEdit.ReportEditService>();
builder.Services.AddScoped<QQCPA.Server.Features.UC010_ReportEdit.ReportFlowService>();
builder.Services.AddScoped<QQCPA.Server.Features.UC011_ReportDelete.ReportDeleteService>();

// UC012 项目详情（财务页签/报告页签/流程进度/流程引擎）
builder.Services.AddScoped<QQCPA.Server.Features.UC012_ProjectDetail.ProjectDetailQuery>();
builder.Services.AddScoped<QQCPA.Server.Features.UC012_ProjectDetail.FlowProgressService>();
builder.Services.AddScoped<QQCPA.Server.Features.Shared.FlowEngine>();
builder.Services.AddScoped<QQCPA.Server.Features.UC012_ProjectDetail.FlowActionService>();
builder.Services.AddScoped<QQCPA.Server.Features.UC012_ProjectDetail.ProjectFinanceService>();
builder.Services.AddScoped<QQCPA.Server.Features.UC012_ProjectDetail.ProjectReportTabService>();

// UC015 收款管理（实收主单 + 已收明细）
builder.Services.AddScoped<QQCPA.Server.Features.UC015_Collection.CollectionListQuery>();
builder.Services.AddScoped<QQCPA.Server.Features.UC015_Collection.CollectionEditService>();

// UC016 付款管理（实付主单 + 已付明细）
builder.Services.AddScoped<QQCPA.Server.Features.UC016_Payable.PayableListQuery>();
builder.Services.AddScoped<QQCPA.Server.Features.UC016_Payable.PayableEditService>();

// UC017 发票管理（列表/编辑/流程）
builder.Services.AddScoped<QQCPA.Server.Features.UC017_Invoice.InvoiceListQuery>();
builder.Services.AddScoped<QQCPA.Server.Features.UC017_Invoice.InvoiceEditService>();
builder.Services.AddScoped<QQCPA.Server.Features.UC017_Invoice.InvoiceFlowService>();

// UC018 发票冲销（列表/编辑/流程/完成动作）
builder.Services.AddScoped<QQCPA.Server.Features.UC018_InvoiceReversal.InvoiceReversalListQuery>();
builder.Services.AddScoped<QQCPA.Server.Features.UC018_InvoiceReversal.InvoiceReversalEditService>();
builder.Services.AddScoped<QQCPA.Server.Features.UC018_InvoiceReversal.InvoiceReversalCompletionService>();
builder.Services.AddScoped<QQCPA.Server.Features.UC018_InvoiceReversal.InvoiceReversalFlowService>();

// UC014 项目财务总表（财务总表 > 项目财务总表）
builder.Services.AddScoped<QQCPA.Server.Features.UC014_ProjectFinanceSummary.ProjectFinanceSummaryQuery>();
builder.Services.AddScoped<QQCPA.Server.Features.UC014_ProjectFinanceSummary.ProjectFinanceSummaryService>();

// UC013 项目群聊：事件总线单例 + FileServer 桥（SignalR 客户端 + 钉钉代理）+ 消息/文件服务
builder.Services.AddSingleton<QQCPA.Server.Features.UC013_ProjectChat.ChatEventBus>();
builder.Services.AddSingleton<QQCPA.Server.Features.UC013_ProjectChat.FileServerBridge>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<QQCPA.Server.Features.UC013_ProjectChat.FileServerBridge>());
builder.Services.AddScoped<QQCPA.Server.Features.UC013_ProjectChat.ChatMessageService>();
builder.Services.AddSingleton<QQCPA.Server.Features.UC013_ProjectChat.ChatFileProxyService>();

builder.Services.AddScoped(sp =>
{
    // 首次解析发生在建立电路的 HTTP 请求内；回退到 AuthenticationStateProvider
    // 覆盖后续解析（HttpContext 已不可用）的场景。
    var httpContext = sp.GetRequiredService<IHttpContextAccessor>().HttpContext;
    if (httpContext?.User.Identity?.IsAuthenticated == true)
        return PermissionService.FromClaims(httpContext.User);

    // 不阻塞异步认证提供者：仅在状态已就绪时采用，否则安全拒绝（重新登录后恢复）。
    var task = sp.GetRequiredService<Microsoft.AspNetCore.Components.Authorization.AuthenticationStateProvider>()
        .GetAuthenticationStateAsync();

    return task.IsCompletedSuccessfully
        ? PermissionService.FromClaims(task.Result.User)
        : PermissionService.FromClaims(new System.Security.Claims.ClaimsPrincipal());
});

builder.Services.AddControllersWithViews();

// 隧道在边缘终止 HTTPS 后以 HTTP 转发到 5002：信任边缘的协议/来源头，
// 否则登录重定向会生成 http:// 地址（钉钉 H5 要求 https）。
builder.Services.Configure<Microsoft.AspNetCore.Builder.ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor
        | Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseForwardedHeaders();

// 部分隧道不在边缘转发 X-Forwarded-Proto。配置 App:PublicBaseUrl 后，
// 仅当请求 Host 与该公网域名一致时把 Scheme 纠正为 https，保证登录重定向不降级。
var publicBaseUrl = builder.Configuration["App:PublicBaseUrl"];
if (!string.IsNullOrWhiteSpace(publicBaseUrl)
    && Uri.TryCreate(publicBaseUrl, UriKind.Absolute, out var publicUri))
{
    app.Use((context, next) =>
    {
        if (string.Equals(context.Request.Host.Host, publicUri.Host, StringComparison.OrdinalIgnoreCase))
            context.Request.Scheme = publicUri.Scheme;

        return next();
    });
}

app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapStaticAssets();
app.MapControllers();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
