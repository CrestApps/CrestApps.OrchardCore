using CrestApps.Core.AI.Completions;
using CrestApps.Core.AI.Services;
using CrestApps.OrchardCore.AI.Chat;
using CrestApps.OrchardCore.AI.Chat.Services;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Chat;

/// <summary>
/// Enabling the AI Usage Analytics feature is what turns usage tracking on, for every client kind the AI client
/// factory creates: chat, embeddings, images, speech-to-text, text-to-speech and realtime.
/// </summary>
public sealed class UsageAnalyticsStartupTests
{
    [Fact]
    public void ConfigureServices_RegistersTheUsageServiceAndObserver()
    {
        var services = new ServiceCollection();

        new UsageAnalyticsStartup().ConfigureServices(services);

        using var provider = services.BuildServiceProvider();
        var isService = provider.GetRequiredService<IServiceProviderIsService>();

        Assert.True(isService.IsService(typeof(IAICompletionUsageService)));
        Assert.True(isService.IsService(typeof(IAICompletionUsageObserver)));
    }

    [Fact]
    public void ConfigureServices_RecordsUsageWithItsAgent_ThroughTheDefaultUsageService()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHttpContextAccessor();
        services.AddSingleton(TimeProvider.System);
        services.AddScoped(_ => Mock.Of<IAICompletionUsageStore>());

        // Act
        new UsageAnalyticsStartup().ConfigureServices(services);

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        // Assert: the observer that saves each request is the service that notes its agent, and there is one, so no
        // request is saved twice.
        var usageService = Assert.IsType<AIAgentCompletionUsageService>(scope.ServiceProvider.GetRequiredService<IAICompletionUsageService>());
        Assert.Same(usageService, Assert.Single(scope.ServiceProvider.GetServices<IAICompletionUsageObserver>().OfType<IAICompletionUsageService>()));
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<DefaultAICompletionUsageService>());
    }
}
