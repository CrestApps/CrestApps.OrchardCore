using CrestApps.OrchardCore.Telnyx;
using CrestApps.OrchardCore.Telnyx.Models;
using CrestApps.OrchardCore.Telnyx.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Framework.Mvc;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Telnyx;

/// <summary>
/// An API base address outside <c>telnyx.com</c> that reaches the settings without the editor (a recipe or appsettings) is
/// replaced by the default, because the account's API key goes to it. That happened without a word, so nobody could tell
/// why the address they configured was not called.
/// </summary>
public sealed class TelnyxRefusedApiAddressTests
{
    private const string Refused = "https://user:hunter2@proxy.example.com/v2/?token=abc123";

    [Theory]
    [InlineData(Refused, "proxy.example.com")]
    [InlineData("http://api.telnyx.com/v2/", "api.telnyx.com")]
    [InlineData("not an address hunter2", null)]
    public void TheVoiceOptions_SayThatAConfiguredAddressIsNotUsed_NamingOnlyItsHost(string address, string host)
    {
        // Arrange
        var logger = new RecordingLogger<TelnyxOptionsConfigurations>();
        var options = new TelnyxOptions();

        // Act
        new TelnyxOptionsConfigurations(Site(new TelnyxSettings { ApiBaseUrl = address }), SecretServices.Create(new EphemeralDataProtectionProvider()), logger).Configure(options);

        // Assert
        Assert.Equal(TelnyxConstants.DefaultApiBaseUrl, options.ApiBaseUrl);
        AssertWarnsOnce(logger.Entries, host);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheSmsOptions_SayThatAConfiguredAddressIsNotUsed_NamingOnlyItsHost(bool fromSiteSettings)
    {
        // Arrange
        var logger = new RecordingLogger<TelnyxSmsOptionsConfiguration>();
        var options = new TelnyxSmsOptions();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string> { [TelnyxConstants.SmsConfigurationSection + ":ApiBaseUrl"] = fromSiteSettings ? null : Refused })
            .Build();
        var site = Site(new TelnyxSmsSettings { IsEnabled = fromSiteSettings, ApiBaseUrl = fromSiteSettings ? Refused : null });

        // Act
        new TelnyxSmsOptionsConfiguration(new TestShellConfiguration(configuration), site, SecretServices.Create(new EphemeralDataProtectionProvider()), logger).Configure(options);

        // Assert
        Assert.Equal(TelnyxConstants.DefaultApiBaseUrl, options.ApiBaseUrl);
        AssertWarnsOnce(logger.Entries, "proxy.example.com");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("https://api.telnyx.com/v2")]
    public void AnAddressThatIsUsed_OrNone_LogsNothing(string address)
    {
        // Arrange
        var voice = new RecordingLogger<TelnyxOptionsConfigurations>();
        var sms = new RecordingLogger<TelnyxSmsOptionsConfiguration>();
        var secrets = SecretServices.Create(new EphemeralDataProtectionProvider());

        // Act
        new TelnyxOptionsConfigurations(Site(new TelnyxSettings { ApiBaseUrl = address }), secrets, voice).Configure(new TelnyxOptions());
        new TelnyxSmsOptionsConfiguration(new TestShellConfiguration(new ConfigurationBuilder().Build()), Site(new TelnyxSmsSettings { IsEnabled = true, ApiBaseUrl = address }), secrets, sms).Configure(new TelnyxSmsOptions());

        // Assert
        Assert.Empty(voice.Entries);
        Assert.Empty(sms.Entries);
    }

    private static void AssertWarnsOnce(IEnumerable<(LogLevel Level, string Message)> entries, string host)
    {
        var (level, message) = Assert.Single(entries);

        Assert.Equal(LogLevel.Warning, level);
        Assert.DoesNotContain("hunter2", message, StringComparison.Ordinal);
        Assert.DoesNotContain("abc123", message, StringComparison.Ordinal);

        if (host is not null)
        {
            Assert.Contains(host, message, StringComparison.Ordinal);
        }
    }

    private static ISiteService Site<T>(T settings)
        where T : new()
    {
        var site = new SiteSettings();
        site.Put(settings);

        return Mock.Of<ISiteService>(service => service.GetSiteSettingsAsync() == Task.FromResult<ISite>(site));
    }
}
