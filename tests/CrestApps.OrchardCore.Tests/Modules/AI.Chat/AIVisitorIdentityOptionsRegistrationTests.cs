using CrestApps.Core.AI.Security;
using CrestApps.Core.Security;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Chat;

public sealed class AIVisitorIdentityOptionsRegistrationTests
{
    [Fact]
    public void ConfigureServices_AppliesVisitorIdentitySiteSettings()
    {
        var settings = new AIVisitorIdentityOptions
        {
            CookieName = "chat-visitor",
            CookieLifetime = TimeSpan.FromDays(30),
            AllowCrossSiteEmbedding = true,
            UsePartitionedCookie = false,
            RemoteAddressMode = RemoteAddressStorageMode.Encrypted,
        };

        var services = new ServiceCollection();
        services.AddSingleton(CreateSiteService(settings));

        new CrestApps.OrchardCore.AI.Chat.Startup().ConfigureServices(services);

        using var serviceProvider = services.BuildServiceProvider();
        var options = serviceProvider.GetRequiredService<IOptions<AIVisitorIdentityOptions>>().Value;

        Assert.Equal("chat-visitor", options.CookieName);
        Assert.Equal(TimeSpan.FromDays(30), options.CookieLifetime);
        Assert.True(options.AllowCrossSiteEmbedding);
        Assert.False(options.UsePartitionedCookie);
        Assert.Equal(RemoteAddressStorageMode.Encrypted, options.RemoteAddressMode);
    }

    [Fact]
    public void ConfigureServices_RegistersWhatTheVisitorIdentityResolverNeeds()
    {
        var services = new ServiceCollection();

        new CrestApps.OrchardCore.AI.Chat.Startup().ConfigureServices(services);

        // The resolver hashes and keeps addresses through these; without them it can't be made.
        Assert.Contains(services, d => d.ServiceType == typeof(CrestApps.Core.Security.IKeyedHasher));
        Assert.Contains(services, d => d.ServiceType == typeof(CrestApps.Core.Security.IRemoteAddressProtector));

        // The hash key is kept in the tenant's database, not in memory, so hashes still match after a restart.
        var keyStore = Assert.Single(services, d => d.ServiceType == typeof(CrestApps.Core.Security.IKeyedHashKeyStore));
        Assert.Equal(typeof(CrestApps.Core.Data.YesSql.Services.YesSqlKeyedHashKeyStore), keyStore.ImplementationType);

        // A tenant runs no hosted services, so the key is loaded once the tenant has started.
        Assert.Contains(services, d => d.ServiceType == typeof(global::OrchardCore.Modules.IModularTenantEvents)
            && d.ImplementationType?.Name == "KeyedHashKeyTenantEvents");
    }

    private static ISiteService CreateSiteService(AIVisitorIdentityOptions settings)
    {
        var site = new Mock<ISite>();
        site.Setup(x => x.GetOrCreate<AIVisitorIdentityOptions>())
            .Returns(settings);

        var siteService = new Mock<ISiteService>();
        siteService.Setup(x => x.GetSiteSettingsAsync())
            .ReturnsAsync(site.Object);

        return siteService.Object;
    }
}
