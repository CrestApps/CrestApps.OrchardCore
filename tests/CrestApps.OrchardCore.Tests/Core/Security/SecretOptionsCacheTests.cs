using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Telnyx;
using CrestApps.OrchardCore.Telnyx.Models;
using CrestApps.OrchardCore.Telnyx.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Framework.Mvc;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Modules;
using OrchardCore.Secrets;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Core.Security;

/// <summary>
/// Options that hold a credential recover on their own after the store of its secret failed, without saving the settings.
/// </summary>
public sealed class SecretOptionsCacheTests
{
    private const string SecretName = "Provider.ApiKey";

    private readonly MutableClock _clock = new();
    private readonly Mock<ISecretManager> _secrets = new();

    private int _reads;

    [Fact]
    public void ASecretThatCannotBeReadOnce_IsReadAgainAfterAWhile_AndThenKept()
    {
        // Arrange
        using var services = CreateServices();
        var monitor = services.GetRequiredService<IOptionsMonitor<ProviderOptions>>();

        FailToRead();

        // Act and assert: the store is down, and isn't asked again for each use.
        Assert.Null(monitor.CurrentValue.ApiKey);
        Assert.Null(monitor.CurrentValue.ApiKey);
        Assert.Equal(1, _reads);

        // The store answers again.
        Answer("the-key");
        Assert.Null(monitor.CurrentValue.ApiKey);

        _clock.UtcNow += SecretOptionsCache<ProviderOptions>.RetryAfter;
        Assert.Equal("the-key", monitor.CurrentValue.ApiKey);

        // A credential that was read is kept, as before.
        _clock.UtcNow += TimeSpan.FromDays(1);
        Assert.Same(monitor.CurrentValue, monitor.CurrentValue);
        Assert.Equal(2, _reads);
    }

    // Orchard Core builds its list of SMS providers once, so the provider must stay in it while the store is down.
    [Fact]
    public void TelnyxSms_StaysEnabledWhileItsSecretCannotBeRead_ButIsNotValid()
    {
        // Arrange
        FailToRead();

        var site = new SiteSettings();
        site.Put(new TelnyxSmsSettings { IsEnabled = true, ApiKeySecretName = SecretName });

        var siteService = Mock.Of<ISiteService>(service => service.GetSiteSettingsAsync() == Task.FromResult<ISite>(site));
        var options = new TelnyxSmsOptions();

        // Act
        new TelnyxSmsOptionsConfiguration(new TestShellConfiguration(new ConfigurationBuilder().Build()), siteService, SecretServices.Create(new EphemeralDataProtectionProvider(), _secrets.Object), NullLogger<TelnyxSmsOptionsConfiguration>.Instance)
            .Configure(options);

        // Assert
        Assert.True(options.IsEnabled);
        Assert.False(options.IsValid);
    }

    private void FailToRead()
        => _secrets
            .Setup(manager => manager.GetSecretAsync(SecretName))
            .Callback(() => _reads++)
            .ThrowsAsync(new HttpRequestException("The store is down."));

    private void Answer(string value)
        => _secrets
            .Setup(manager => manager.GetSecretAsync(SecretName))
            .Callback(() => _reads++)
            .ReturnsAsync(new TextSecret { Text = value });

    private ServiceProvider CreateServices()
        => new ServiceCollection()
            .AddLogging()
            .AddLocalization()
            .AddSingleton<IClock>(_clock)
            .AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider())
            .AddSingleton(_secrets.Object)
            .AddOptions()
            .AddTransient<IConfigureOptions<ProviderOptions>, ProviderOptionsConfiguration>()
            .AddSecretOptionsCache<ProviderOptions>()
            .BuildServiceProvider();

    private sealed class ProviderOptions
    {
        public string ApiKey { get; set; }
    }

    private sealed class ProviderOptionsConfiguration : IConfigureOptions<ProviderOptions>
    {
        private readonly IServiceProvider _serviceProvider;

        public ProviderOptionsConfiguration(IServiceProvider serviceProvider)
        {
            _serviceProvider = serviceProvider;
        }

        public void Configure(ProviderOptions options)
            => options.ApiKey = _serviceProvider.ReadOptionsSecret<ProviderOptions>("Tests.Provider", new StoredSecret(null, SecretName), NullLogger.Instance);
    }

    private sealed class MutableClock : IClock
    {
        public DateTime UtcNow { get; set; } = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        public ITimeZone GetTimeZone(string timeZoneId) => throw new NotSupportedException();

        public ITimeZone[] GetTimeZones() => throw new NotSupportedException();

        public ITimeZone GetSystemTimeZone() => throw new NotSupportedException();

        public DateTimeOffset ConvertToTimeZone(DateTimeOffset dateTimeOffset, ITimeZone timeZone) => throw new NotSupportedException();
    }
}
