using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QQCPA.Server.Data;
using QQCPA.Server.Data.Entities;
using QQCPA.Server.Services.Auth;

namespace QQCPA.Server.Controllers;

/// <summary>
/// 钉钉登录/绑定的服务端端点。使用普通表单 POST（原生提交）以便由 HttpContext 写登录 Cookie；
/// 所有 POST 由 [AutoValidateAntiforgeryToken] 校验页面渲染的防伪令牌。
/// </summary>
[AutoValidateAntiforgeryToken]
public sealed class AuthController : Controller
{
    private readonly LoginService _loginService;
    private readonly UserBinder _userBinder;
    private readonly DingTalkApiClient _dingTalk;
    private readonly AuditLogService _audit;
    private readonly SageLightDbContext _db;
    private readonly IWebHostEnvironment _environment;
    private readonly BindTokenService _bindTokens;
    private readonly IConfiguration _configuration;
    private readonly ILogger<AuthController> _logger;

    public AuthController(
        LoginService loginService,
        UserBinder userBinder,
        DingTalkApiClient dingTalk,
        AuditLogService audit,
        SageLightDbContext db,
        IWebHostEnvironment environment,
        BindTokenService bindTokens,
        IConfiguration configuration,
        ILogger<AuthController> logger)
    {
        _loginService = loginService;
        _userBinder = userBinder;
        _dingTalk = dingTalk;
        _audit = audit;
        _db = db;
        _environment = environment;
        _bindTokens = bindTokens;
        _configuration = configuration;
        _logger = logger;
    }

    [HttpPost("/auth/dingtalk")]
    public async Task<IActionResult> DingTalk([FromForm] string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
            return Redirect("/login?error=" + Uri.EscapeDataString("缺少钉钉授权码，请重新进入应用"));

        string dingTalkUserid;
        try
        {
            dingTalkUserid = await _dingTalk.GetUseridByCodeAsync(code);
        }
        catch (DingTalkApiException ex)
        {
            return Redirect("/login?error=" + Uri.EscapeDataString(ex.Message));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException
                                       or JsonException or InvalidOperationException)
        {
            // 钉钉不可达、网关返回非 JSON、或本地缺配置：不能让用户看到 500。
            _logger.LogError(ex, "钉钉免登换取 userid 失败");
            return Redirect("/login?error=" +
                            Uri.EscapeDataString("钉钉登录暂时不可用，请稍后重试"));
        }

        var result = await _loginService.LoginByDingTalkAsync(dingTalkUserid);
        switch (result.Error)
        {
            case LoginError.NotMapped:
                return Redirect("/bind?token=" +
                                Uri.EscapeDataString(_bindTokens.Create(dingTalkUserid)));
            case LoginError.AccountDisabled:
                return Redirect("/login?error=" + Uri.EscapeDataString("账号已停用，请联系管理员"));
            case LoginError.SystemError:
                return Redirect("/login?error=" + Uri.EscapeDataString("系统错误，请稍后重试"));
        }

        await SignInAsync(result.User!);
        return Redirect("/");
    }

    [HttpPost("/auth/bind")]
    public async Task<IActionResult> Bind(
        [FromForm] string? bindToken,
        [FromForm] string? loginName,
        [FromForm] string? password)
    {
        // 只信任服务端签发的短期令牌里的钉钉身份，不信任客户端表单值。
        var dingTalkUserid = _bindTokens.Validate(bindToken);
        if (dingTalkUserid is null)
            return Redirect("/login?error=" +
                            Uri.EscapeDataString("绑定会话已过期，请重新进入应用"));

        if (string.IsNullOrWhiteSpace(loginName) || string.IsNullOrWhiteSpace(password))
            return Redirect(BindUrl(bindToken!, "请输入系统账号与密码"));

        var outcome = await _userBinder.BindAsync(dingTalkUserid, loginName.Trim(), password);
        if (outcome != BindOutcome.Success)
            return Redirect(BindUrl(bindToken!, Message(outcome)));

        var result = await _loginService.LoginByDingTalkAsync(dingTalkUserid);
        if (result.User is null)
            return Redirect(BindUrl(bindToken!, "绑定成功但登录失败，请重试"));

        await SignInAsync(result.User);
        return Redirect("/");
    }

    [HttpGet("/auth/logout")]
    public async Task<IActionResult> Logout()
    {
        if (int.TryParse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var userId) && userId > 0)
            await _audit.WriteAsync(userId, "系统登录", "退出", "退出系统");

        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return Redirect("/login");
    }

    /// <summary>开发期登录旁路；仅 Development 可用，生产环境启动时已在 Program 拒绝启用配置。</summary>
    [HttpGet("/dev-login")]
    public async Task<IActionResult> DevLogin(string? user)
    {
        if (!_environment.IsDevelopment()
            || !_configuration.GetValue<bool>("DevAuth:Enabled")
            || string.IsNullOrWhiteSpace(user))
        {
            return NotFound();
        }

        var entity = await _db.SysUsers.AsNoTracking()
            .FirstOrDefaultAsync(u => u.LoginName == user);

        if (entity is null || !LoginService.IsLoginAllowed(entity.Status))
            return NotFound();

        await SignInAsync(entity);
        return Redirect("/");
    }

    private async Task SignInAsync(SysUser user)
    {
        var principal = _loginService.BuildPrincipal(user);
        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            principal,
            new AuthenticationProperties
            {
                IsPersistent = true,
                ExpiresUtc = DateTimeOffset.UtcNow.AddHours(8),
            });

        await _audit.WriteAsync(user.UserId, "系统登录", "登录",
            $"用户 {user.Name}（{user.LoginName}）登录系统");
    }

    private static string BindUrl(string bindToken, string message) =>
        "/bind?token=" + Uri.EscapeDataString(bindToken)
        + "&error=" + Uri.EscapeDataString(message);

    private static string Message(BindOutcome outcome) => outcome switch
    {
        BindOutcome.UserNotFound => "账号不存在",
        BindOutcome.WrongPassword => "密码错误",
        BindOutcome.AccountDisabled => "账号已停用，请联系管理员",
        BindOutcome.UserBoundToOtherDingTalk => "该账号已绑定其他钉钉用户，请联系管理员解绑",
        BindOutcome.DingTalkBoundToOtherUser => "该钉钉用户已绑定其他系统账号，请联系管理员",
        _ => "绑定失败，请重试",
    };
}
