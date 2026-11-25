using Microsoft.AspNetCore.DataProtection;
using QQCPA.Server.Services.Auth;
using Xunit;

namespace QQCPA.Server.Tests.Services;

public class BindTokenServiceTests
{
    private static BindTokenService Service(Func<DateTimeOffset>? now = null) =>
        new(new EphemeralDataProtectionProvider(), now);

    [Fact]
    public void Round_trips_the_dingtalk_userid()
    {
        var service = Service();

        var token = service.Create("dt-123");
        var userid = service.Validate(token);

        Assert.Equal("dt-123", userid);
    }

    [Fact]
    public void Rejects_a_tampered_token()
    {
        var service = Service();
        var token = service.Create("dt-123");
        var tampered = token[..^2] + "xx";

        Assert.Null(service.Validate(tampered));
    }

    [Fact]
    public void Rejects_an_expired_token()
    {
        var issued = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var token = Service(() => issued).Create("dt-123");

        var later = Service(() => issued.AddMinutes(10));
        Assert.Null(later.Validate(token));
    }

    [Fact]
    public void Rejects_blank_token()
    {
        Assert.Null(Service().Validate(null));
        Assert.Null(Service().Validate(""));
    }
}
