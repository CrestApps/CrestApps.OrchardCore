using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Environment.Shell.Configuration;
using OrchardCore.Jobs;

namespace CrestApps.OrchardCore.Tests.Core.YesSql.Upgrades;

public sealed class JobRecoveryTests
{
    [Fact]
    public void ASiteWithLiveCalls_GivesUpTheRunOfAStoppedServer_AfterTwoMinutes()
        => Assert.Equal(2, GetAbandonedAfterMinutes(configured: null));

    [Fact]
    public void ALimitTheSiteConfigured_IsKept()
        => Assert.Equal(7, GetAbandonedAfterMinutes(configured: "7"));

    private static int GetAbandonedAfterMinutes(string configured)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string> { ["Jobs:AbandonedAfterMinutes"] = configured })
            .Build();
        var shellConfiguration = new Mock<IShellConfiguration>();
        shellConfiguration.Setup(value => value.GetSection(It.IsAny<string>())).Returns((string key) => configuration.GetSection(key));
        shellConfiguration.Setup(value => value[It.IsAny<string>()]).Returns((string key) => configuration[key]);

        var services = new ServiceCollection().AddSingleton(shellConfiguration.Object);

        // Two features ask for it, one before and one after Orchard Core reads the configuration.
        services.AddFastJobRecovery();
        services.Configure<JobExecutionOptions>(configuration.GetSection("Jobs"));
        services.AddFastJobRecovery();

        using var provider = services.BuildServiceProvider();

        return provider.GetRequiredService<IOptions<JobExecutionOptions>>().Value.AbandonedAfterMinutes;
    }
}
