using System.Security.Cryptography;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging.Abstractions;

namespace CrestApps.OrchardCore.Tests.Core.Services;

public sealed class ProtectedSettingExtensionsTests
{
    private const string Purpose = "Tests.ProtectedSetting";

    [Fact]
    public void ProtectSetting_ThenUnprotectSetting_GivesTheSecretBack()
    {
        // Arrange
        var provider = new EphemeralDataProtectionProvider();

        // Act
        var stored = provider.ProtectSetting(Purpose, "sk_test_123");

        // Assert
        Assert.NotEqual("sk_test_123", stored);
        Assert.Equal("sk_test_123", provider.UnprotectSetting(Purpose, stored));
    }

    [Fact]
    public void AnEmptySetting_StaysEmpty()
    {
        // Arrange
        var provider = new EphemeralDataProtectionProvider();

        // Act & Assert
        Assert.Null(provider.ProtectSetting(Purpose, null));
        Assert.Equal(string.Empty, provider.ProtectSetting(Purpose, string.Empty));
        Assert.Null(provider.UnprotectSetting(Purpose, null));
        Assert.Null(provider.UnprotectSettingOrDefault(Purpose, string.Empty, NullLogger.Instance, "secret"));
    }

    [Fact]
    public void OnlyASecretOfThisTenant_AndPurpose_CanBeUnprotected()
    {
        // Arrange
        var provider = new EphemeralDataProtectionProvider();

        // Act & Assert
        Assert.True(provider.CanUnprotectSetting(Purpose, provider.ProtectSetting(Purpose, "sk_test_123")));
        Assert.False(provider.CanUnprotectSetting(Purpose, provider.ProtectSetting("Tests.Other", "sk_test_123")));
        Assert.False(provider.CanUnprotectSetting(Purpose, new EphemeralDataProtectionProvider().ProtectSetting(Purpose, "sk_test_123")));
        Assert.False(provider.CanUnprotectSetting(Purpose, "sk_test_123"));
        Assert.False(provider.CanUnprotectSetting(Purpose, null));
    }

    /// <summary>
    /// Verifies that protected text is recognized however it is written, so nobody can pass it off as clear text.
    /// </summary>
    [Fact]
    public void ProtectedText_IsRecognized_HoweverItIsWritten()
    {
        // Arrange
        var stored = new EphemeralDataProtectionProvider().ProtectSetting(Purpose, "sk_test_123");

        // Act & Assert
        Assert.True(ProtectedSettingExtensions.IsProtectedSetting(stored));
        Assert.True(ProtectedSettingExtensions.IsProtectedSetting("    " + stored));
        Assert.True(ProtectedSettingExtensions.IsProtectedSetting(stored + "\r\n"));
        Assert.True(ProtectedSettingExtensions.IsProtectedSetting(stored.Insert(2, " \t").Insert(40, "\n")));
        Assert.True(ProtectedSettingExtensions.IsProtectedSetting(stored.Replace('-', '+').Replace('_', '/') + "=="));
        Assert.False(ProtectedSettingExtensions.IsProtectedSetting("CfDJ8"));
        Assert.False(ProtectedSettingExtensions.IsProtectedSetting(new string(' ', 100) + "CfDJ8"));
        Assert.False(ProtectedSettingExtensions.IsProtectedSetting("sk_test_" + new string('a', 100)));
        Assert.False(ProtectedSettingExtensions.IsProtectedSetting(null));
    }

    [Fact]
    public void ASettingProtectedWithOtherKeys_ThrowsOrIsTreatedAsNotEntered()
    {
        // Arrange
        var stored = new EphemeralDataProtectionProvider().ProtectSetting(Purpose, "sk_test_123");
        var provider = new EphemeralDataProtectionProvider();

        // Act & Assert
        Assert.ThrowsAny<CryptographicException>(() => provider.UnprotectSetting(Purpose, stored));
        Assert.Null(provider.UnprotectSettingOrDefault(Purpose, stored, NullLogger.Instance, "secret"));
    }
}
