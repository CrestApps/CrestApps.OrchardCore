using CrestApps.Core.AI.AzureAIInference;
using CrestApps.Core.AI.OpenAI;
using CrestApps.Core.AI.OpenAI.Azure;
using CrestApps.Core.AI.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Moq;
using OrchardCore.Environment.Shell.Configuration;

namespace CrestApps.OrchardCore.Tests.Modules.AI;

/// <summary>
/// The provider modules register the providers themselves, not through the CrestApps.Core registration methods, so they
/// must also register what those methods add for the providers.
/// </summary>
public sealed class AIProviderStartupRegistrationTests
{
    [Fact]
    public void AzureOpenAIStartup_RegistersTheClientCacheAndTheNamedHttpClient()
    {
        var services = new ServiceCollection();
        var shellConfiguration = new Mock<IShellConfiguration>();
        shellConfiguration
            .Setup(configuration => configuration.GetSection(It.IsAny<string>()))
            .Returns<string>(key => new ConfigurationBuilder().Build().GetSection(key));

        new CrestApps.OrchardCore.OpenAI.Azure.Startup(
            Mock.Of<IStringLocalizer<CrestApps.OrchardCore.OpenAI.Azure.Startup>>(),
            shellConfiguration.Object).ConfigureServices(services);

        using var serviceProvider = services.BuildServiceProvider();

        Assert.NotNull(serviceProvider.GetService<AIProviderClientCache>());
        AssertProviderHttpClient(serviceProvider, AzureOpenAIConstants.HttpClientName);
    }

    [Fact]
    public void OpenAIStartup_RegistersTheClientCacheAndTheNamedHttpClient()
    {
        var services = new ServiceCollection();

        new CrestApps.OrchardCore.OpenAI.Startup(Mock.Of<IStringLocalizer<CrestApps.OrchardCore.OpenAI.Startup>>())
            .ConfigureServices(services);

        using var serviceProvider = services.BuildServiceProvider();

        Assert.NotNull(serviceProvider.GetService<AIProviderClientCache>());
        AssertProviderHttpClient(serviceProvider, OpenAIConstants.HttpClientName);
    }

    [Fact]
    public void AzureAIInferenceStartup_RegistersTheNamedHttpClient()
    {
        var services = new ServiceCollection();

        new CrestApps.OrchardCore.AzureAIInference.Startup(Mock.Of<IStringLocalizer<CrestApps.OrchardCore.AzureAIInference.Startup>>())
            .ConfigureServices(services);

        using var serviceProvider = services.BuildServiceProvider();

        AssertProviderHttpClient(serviceProvider, AzureAIInferenceConstants.HttpClientName);
    }

    // AddCoreAIProviderHttpClient() removes the HttpClient time limit, because the SDK applies its own. A client name
    // that nothing registered gets the default limit of 100 seconds.
    private static void AssertProviderHttpClient(IServiceProvider serviceProvider, string name)
    {
        using var client = serviceProvider.GetRequiredService<IHttpClientFactory>().CreateClient(name);

        Assert.Equal(Timeout.InfiniteTimeSpan, client.Timeout);
    }
}
