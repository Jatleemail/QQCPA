using System.Security.Claims;
using FubarDev.FtpServer.AccountManagement;

namespace QQCPA.FileServer;

/// <summary>
/// 简单的账号密码会员认证：校验配置中的单一账号（默认 qqcpa/qqcpa123），
/// 与 QQCPA 客户端 FileService 使用的 FTP 凭据保持一致。
/// </summary>
public sealed class CustomMembershipProvider : IMembershipProvider
{
    private readonly string _username;
    private readonly string _password;

    public CustomMembershipProvider(string username, string password)
    {
        _username = username;
        _password = password;
    }

    public Task<MemberValidationResult> ValidateUserAsync(string username, string password)
    {
        if (string.Equals(username, _username, StringComparison.Ordinal)
            && string.Equals(password, _password, StringComparison.Ordinal))
        {
            var identity = new ClaimsIdentity("custom");
            identity.AddClaim(new Claim(ClaimsIdentity.DefaultNameClaimType, username));
            identity.AddClaim(new Claim(ClaimTypes.Role, "user"));
            var principal = new ClaimsPrincipal(identity);

            return Task.FromResult(
                new MemberValidationResult(MemberValidationStatus.AuthenticatedUser, principal));
        }

        return Task.FromResult(new MemberValidationResult(MemberValidationStatus.InvalidLogin));
    }
}
