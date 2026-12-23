using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Recipes;

/// <summary>
/// An <c>AIProviderConnections</c> recipe step that names a secret for the key of a connection removes the key the
/// connection stored, so it can't come back when the reference goes. The handlers run in the order they are registered.
/// </summary>
public sealed class AIProviderConnectionSecretTests
{
    private const string StoredKey = "stored-protected-key";

    private readonly EphemeralDataProtectionProvider _protection = new();

    public static TheoryData<string, string> Providers => new()
    {
        { "OpenAI", "OpenAIConnectionMetadata" },
        { "Azure", "AzureConnectionMetadata" },
        { "AzureAIInference", "AzureAIInferenceConnectionMetadata" },
    };

    [Theory]
    [MemberData(nameof(Providers))]
    public async Task NamingASecret_RemovesTheStoredKey_SoItNeverComesBack(string source, string metadata)
    {
        // Arrange
        var connection = CreateConnection(source, metadata);

        // Act
        await UpdateAsync(connection, """{"Properties":{"SecretReferences":{"Names":{"ApiKey":"AI.ApiKey"}}}}""");

        // Assert
        Assert.Equal("AI.ApiKey", connection.GetStoredSecret("ApiKey", null).SecretName);
        Assert.Null(GetKey(connection, metadata));

        // Removing the reference leaves the connection without a key.
        await UpdateAsync(connection, """{"Properties":{"SecretReferences":{"Names":{"ApiKey":""}}}}""");

        Assert.False(connection.GetStoredSecret("ApiKey", GetKey(connection, metadata)).IsSet);
    }

    [Theory]
    [MemberData(nameof(Providers))]
    public async Task BringingAKey_ReplacesTheSecret_AndIsStoredProtected(string source, string metadata)
    {
        // Arrange
        var connection = CreateConnection(source, metadata);
        connection.SetSecretName("ApiKey", "AI.ApiKey");

        // Act
        await UpdateAsync(connection, $$$$"""{"Properties":{"{{{{metadata}}}}":{"ApiKey":"new-key"}}}""");

        // Assert
        Assert.Null(connection.GetStoredSecret("ApiKey", null).SecretName);
        Assert.Equal("new-key", _protection.CreateProtector(AIConstants.ConnectionProtectorName).Unprotect(GetKey(connection, metadata)));
    }

    private static AIProviderConnection CreateConnection(string source, string metadata)
        => new()
        {
            Source = source,
            Properties = new Dictionary<string, object>
            {
                [metadata] = new JsonObject { ["Endpoint"] = "https://ai.example.com/", ["ApiKey"] = StoredKey },
            },
        };

    private static string GetKey(AIProviderConnection connection, string metadata)
        => JsonSerializer.SerializeToNode(connection.Properties)[metadata]?["ApiKey"]?.GetValue<string>();

    private async Task UpdateAsync(AIProviderConnection connection, string recipe)
    {
        await using var services = CreateServices();

        var context = new UpdatingContext<AIProviderConnection>(connection, JsonNode.Parse(recipe));

        foreach (var handler in services.GetServices<ICatalogEntryHandler<AIProviderConnection>>())
        {
            await handler.UpdatingAsync(context, TestContext.Current.CancellationToken);
        }
    }

    // The startups run as they do on a site: the one of the connections first, then the ones of the providers.
    private ServiceProvider CreateServices()
    {
        var services = new ServiceCollection()
            .AddLogging()
            .AddOptions()
            .AddSingleton<IDataProtectionProvider>(_protection)
            .AddSingleton<IHttpContextAccessor, HttpContextAccessor>()
            .AddSingleton<IClock, StubClock>()
            .AddSingleton(typeof(IStringLocalizer<>), typeof(PassThroughStringLocalizer<>))
            .AddSingleton(Mock.Of<INamedCatalog<AIProviderConnection>>());

        new CrestApps.OrchardCore.AI.ConnectionManagementStartup().ConfigureServices(services);
        new CrestApps.OrchardCore.OpenAI.ConnectionManagementStartup(new PassThroughStringLocalizer<CrestApps.OrchardCore.OpenAI.ConnectionManagementStartup>()).ConfigureServices(services);
        new CrestApps.OrchardCore.OpenAI.Azure.ConnectionManagementStartup(new PassThroughStringLocalizer<CrestApps.OrchardCore.OpenAI.Azure.ConnectionManagementStartup>()).ConfigureServices(services);
        new CrestApps.OrchardCore.AzureAIInference.ConnectionManagementStartup(new PassThroughStringLocalizer<CrestApps.OrchardCore.AzureAIInference.ConnectionManagementStartup>()).ConfigureServices(services);

        return services.BuildServiceProvider();
    }
}
