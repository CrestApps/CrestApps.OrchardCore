using System.Net.Http;
using System.Reflection;
using CrestApps.Core.AI.Clients;
using CrestApps.Core.AI.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Moq;
using OrchardCore.Environment.Shell.Configuration;
using OrchardCore.Modules;
using AzureAIInferenceStartup = CrestApps.OrchardCore.AzureAIInference.Startup;
using AzureOpenAIStartup = CrestApps.OrchardCore.OpenAI.Azure.Startup;
using OpenAIStartup = CrestApps.OrchardCore.OpenAI.Startup;

namespace CrestApps.OrchardCore.Tests.Modules.AI;

/// <summary>
/// The provider modules register CrestApps.Core's client providers themselves, rather than through Core's
/// <c>AddCoreAI…()</c> methods, so a dependency Core adds to a provider has to be registered here too. Core 2.0.0-preview.399
/// added <see cref="AIProviderClientCache"/> and a named <see cref="HttpClient"/>, and creating any AI profile failed with
/// "Unable to resolve service for type AIProviderClientCache".
/// </summary>
public sealed class ProviderStartupRegistrationTests
{
    public static TheoryData<string> Providers => ["OpenAI", "AzureOpenAI", "AzureAIInference"];

    [Theory]
    [MemberData(nameof(Providers))]
    public void ConfigureServices_RegistersEveryConcreteDependencyOfTheClientProviders(string provider)
    {
        var services = ConfigureServices(provider);

        var providerTypes = services
            .Where(descriptor => descriptor.ServiceType == typeof(IAIClientProvider) && descriptor.ImplementationType is not null)
            .Select(descriptor => descriptor.ImplementationType!)
            .ToList();

        Assert.NotEmpty(providerTypes);

        foreach (var providerType in providerTypes)
        {
            foreach (var parameter in GetConstructorParameters(providerType))
            {
                // Interfaces and options come from the host. A concrete class has to be registered by someone, and
                // nothing outside the provider registers Core's provider services.
                if (parameter.ParameterType.IsInterface || parameter.ParameterType.IsAbstract || parameter.ParameterType.IsGenericType)
                {
                    continue;
                }

                Assert.True(
                    services.Any(descriptor => descriptor.ServiceType == parameter.ParameterType),
                    $"{providerType.Name} needs {parameter.ParameterType.Name}, which the {provider} startup does not register.");
            }
        }
    }

    [Theory]
    [MemberData(nameof(Providers))]
    public void ConfigureServices_RegistersTheHttpClientFactory(string provider)
    {
        var services = ConfigureServices(provider);

        Assert.Contains(services, descriptor => descriptor.ServiceType == typeof(IHttpClientFactory));
    }

    [Theory]
    [InlineData("OpenAI")]
    [InlineData("AzureOpenAI")]
    public void ConfigureServices_RegistersTheClientCacheAsASingleton(string provider)
    {
        var services = ConfigureServices(provider);

        Assert.Contains(services, descriptor =>
            descriptor.ServiceType == typeof(AIProviderClientCache) &&
            descriptor.Lifetime == ServiceLifetime.Singleton);
    }

    private static ServiceCollection ConfigureServices(string provider)
    {
        var services = new ServiceCollection();

        StartupBase startup = provider switch
        {
            "OpenAI" => new OpenAIStartup(Mock.Of<IStringLocalizer<OpenAIStartup>>()),
            "AzureOpenAI" => new AzureOpenAIStartup(Mock.Of<IStringLocalizer<AzureOpenAIStartup>>(), Mock.Of<IShellConfiguration>()),
            "AzureAIInference" => new AzureAIInferenceStartup(Mock.Of<IStringLocalizer<AzureAIInferenceStartup>>()),
            _ => throw new ArgumentOutOfRangeException(nameof(provider), provider, null),
        };

        startup.ConfigureServices(services);

        return services;
    }

    private static ParameterInfo[] GetConstructorParameters(Type type)
        => type.GetConstructors(BindingFlags.Public | BindingFlags.Instance)
            .OrderByDescending(constructor => constructor.GetParameters().Length)
            .First()
            .GetParameters();
}
