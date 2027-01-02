using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Environment.Shell.Configuration;
using OrchardCore.Jobs;

namespace CrestApps.OrchardCore.Tests.Core.YesSql.Upgrades;

/// <summary>
/// Orchard Core starts every job that is due at once. A feature with a job limits that, unless the site says otherwise.
/// </summary>
public sealed class JobRunLimitTests
{
    [Theory]
    [InlineData(null, 20)]
    [InlineData("0", 0)]
    [InlineData("7", 7)]
    [InlineData("50", 50)]
    public void AServerRunsTwentyJobsAtOnce_UnlessTheSiteConfiguredIt(string configured, int expected)
    {
        // Arrange
        var configuration = new ShellConfiguration(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string> { ["Jobs:MaxConcurrentRunsPerServer"] = configured })
            .Build());
        using var services = new ServiceCollection()
            .AddSingleton<IShellConfiguration>(configuration)
            .Configure<JobExecutionOptions>(configuration.GetSection("Jobs"))
            .ReplaceBackgroundTask("First", "Contoso.FirstBackgroundTask")
            .ReplaceBackgroundTask("Second", "Contoso.SecondBackgroundTask")
            .BuildServiceProvider();

        // Act
        var options = services.GetRequiredService<IOptions<JobExecutionOptions>>().Value;

        // Assert
        Assert.Equal(expected, options.MaxConcurrentRunsPerServer);
        Assert.Equal(4, options.MaxConcurrentRuns);
    }
}
