using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.DataProtection;

namespace CrestApps.OrchardCore.Tests.Core.Security;

/// <summary>
/// A secret that may be protected already is protected once.
/// </summary>
public sealed class ProtectSettingOnceTests
{
    private const string Purpose = "test";

    private readonly EphemeralDataProtectionProvider _provider = new();

    [Theory]
    [InlineData("p")]
    [InlineData("CfDJ8-is-how-this-password-starts")]
    [InlineData("-----BEGIN OPENSSH PRIVATE KEY-----\nb3BlbnNzaC1rZXktdjEAAAAABG5vbmUAAAAEbm9uZQAAAAAAAAABAAAAMwAAAAtzc2gtZW\n-----END OPENSSH PRIVATE KEY-----")]
    public void ClearText_IsProtected_AndReadBack(string secret)
    {
        // Act
        var stored = _provider.ProtectSettingOnce(Purpose, secret);

        // Assert
        Assert.NotEqual(secret, stored);
        Assert.Equal(secret, _provider.UnprotectSetting(Purpose, stored));
    }

    [Fact]
    public void AProtectedValue_IsLeftAsItIs_AlsoWhenItCannotBeRead()
    {
        // Arrange
        var own = _provider.ProtectSetting(Purpose, "p");
        var fromAnotherSite = new EphemeralDataProtectionProvider().ProtectSetting(Purpose, "p");

        // Act & Assert
        Assert.Equal(own, _provider.ProtectSettingOnce(Purpose, own));
        Assert.Equal(fromAnotherSite, _provider.ProtectSettingOnce(Purpose, fromAnotherSite));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void AnEmptyValue_StaysEmpty(string value)
        => Assert.Equal(value, _provider.ProtectSettingOnce(Purpose, value));
}
