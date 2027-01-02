using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.AzureAIInference;
using CrestApps.Core.AI.Clients;
using CrestApps.Core.AI.Connections;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.OpenAI;
using CrestApps.Core.AI.OpenAI.Azure;
using CrestApps.Core.AI.OpenAI.Models;
using CrestApps.Core.AI.Services;
using CrestApps.Core.Azure.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Handlers;
using CrestApps.OrchardCore.AI.Deployments.Sources;
using CrestApps.OrchardCore.AI.Deployments.Steps;
using CrestApps.OrchardCore.AI.Recipes;
using CrestApps.OrchardCore.AzureAIInference.Handlers;
using CrestApps.OrchardCore.AzureAIInference.Models;
using CrestApps.OrchardCore.Core.Handlers;
using CrestApps.OrchardCore.OpenAI.Azure.Handlers;
using CrestApps.OrchardCore.OpenAI.Handlers;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Recipes;

/// <summary>
/// The AI provider connections of a site: a store in memory, with the real manager, the real recipe step and the handlers
/// of CrestApps.Core, of the AI module and of the providers, in the order a site registers them.
/// </summary>
internal sealed class AIConnectionSite : IAsyncDisposable
{
    public const string ConnectionId = "4qkc7h2m9x1r5t8v3w6y0z2b4d";
    public const string Address = "https://ai.example.com/v1";
    public const string StoredKey = "stored-key";

    private readonly ServiceProvider _provider;
    private readonly AIEndpointPolicy _endpointPolicy;

    public AIConnectionSite(bool allowPrivateNetwork = false)
    {
        // A site that allows a private network may call the server a test runs on this machine.
        _endpointPolicy = allowPrivateNetwork
            ? new AIEndpointPolicy(null, Options.Create(new AIEgressOptions { AllowPrivateNetwork = true }))
            : AIEndpointPolicies.PublicHosts;

        var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IConfiguration>(new ConfigurationBuilder().Build())
            .AddSingleton<IHttpContextAccessor>(new HttpContextAccessor())
            .AddSingleton<IDataProtectionProvider>(Protection)
            .AddSingleton(typeof(IStringLocalizer<>), typeof(PassThroughStringLocalizer<>))
            .AddSingleton(Mock.Of<IClock>(clock => clock.UtcNow == new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)))
            .Configure<AIEgressOptions>(options => options.AllowPrivateNetwork = allowPrivateNetwork)
            .Configure<AIOptions>(options =>
            {
                foreach (var source in new[] { OpenAIConstants.ClientName, AzureOpenAIConstants.ClientName, AzureAIInferenceConstants.ClientName })
                {
                    options.AddConnectionSource(source, _ => { });
                }
            })
            .AddCoreAIServices()
            .AddAIEgressGuards()
            .AddSingleton<IAIProviderConnectionStore>(Connections)
            .AddSingleton<INamedCatalog<AIProviderConnection>>(Connections)
            .AddScoped<ICatalogEntryHandler<AIProviderConnection>, AIProviderConnectionHandler>()
            .AddScoped<ICatalogEntryHandler<AIProviderConnection>, ImportedCredentialHandler<AIProviderConnection>>()
            .AddScoped<ICatalogEntryHandler<AIProviderConnection>, OpenAIProviderConnectionSettingsHandler>()
            .AddScoped<ICatalogEntryHandler<AIProviderConnection>, AzureOpenAIConnectionSettingsHandler>()
            .AddScoped<ICatalogEntryHandler<AIProviderConnection>, AzureAIInferenceConnectionSettingsHandler>()
            .AddTransient<IAIProviderConnectionHandler, OpenAIProviderConnectionHandler>()
            .AddTransient<IAIProviderConnectionHandler, AzureOpenAIConnectionHandler>()
            .AddTransient<IAIProviderConnectionHandler, AzureAIInferenceConnectionHandler>();

        new CustomLlmStartup().ConfigureServices(services);

        _provider = services.BuildServiceProvider();
    }

    public EphemeralDataProtectionProvider Protection { get; } = new();

    public ConnectionStore Connections { get; } = new();

    public RecordingLogger<AIProviderConnectionsStep> Logger { get; } = new();

    /// <summary>
    /// Runs the AIProviderConnections step of a recipe, in a scope of its own as a site does.
    /// </summary>
    public async Task<IList<string>> ImportAsync(params JsonNode[] connections)
    {
        await using var scope = _provider.CreateAsyncScope();
        var handlers = scope.ServiceProvider.GetServices<ICatalogEntryHandler<AIProviderConnection>>().ToArray();
        var manager = new NamedSourceCatalogManager<AIProviderConnection>(Connections, handlers, NullLogger<NamedSourceCatalogManager<AIProviderConnection>>.Instance);
        var step = new AIProviderConnectionsStep(manager, handlers, scope.ServiceProvider.GetRequiredService<IOptions<AIOptions>>(), Logger, _endpointPolicy, new PassThroughStringLocalizer<AIProfileStep>());

        return await RecipeRoundTrip.RunAsync(step, new JsonObject { ["name"] = AIProviderConnectionsStep.StepKey, [nameof(Connections)] = new JsonArray([.. connections.Select(ReadByTheExecutor)]) });
    }

    // Orchard Core's recipe executor puts every string in again, which then no longer converts to another type, such as a date.
    private static JsonNode ReadByTheExecutor(JsonNode node)
        => node switch
        {
            JsonObject item => new JsonObject(item.Select(property => KeyValuePair.Create(property.Key, ReadByTheExecutor(property.Value)))),
            JsonArray items => new JsonArray([.. items.Select(ReadByTheExecutor)]),
            JsonValue value when value.GetValueKind() == JsonValueKind.String => JsonValue.Create(value.GetValue<string>()),
            _ => node?.DeepClone(),
        };

    /// <summary>
    /// Runs the deployment step that exports every connection, and returns the recipe step it writes.
    /// </summary>
    public async Task<JsonObject> ExportAsync()
        => await RecipeRoundTrip.ExportAsync(
            new AIProviderConnectionDeploymentSource(Connections, _provider.GetServices<IAIProviderConnectionHandler>(), NullLogger<AIProviderConnectionDeploymentSource>.Instance),
            new AIProviderConnectionDeploymentStep { IncludeAll = true });

    /// <summary>
    /// Sends a chat turn through a connection, as an AI profile does.
    /// </summary>
    /// <param name="connection">The connection.</param>
    /// <param name="afterItsScope">Whether the scope the client was made in ends before the turn.</param>
    public async Task<string> AskAsync(AIProviderConnection connection, bool afterItsScope = false)
    {
        await using var scope = _provider.CreateAsyncScope();
        using var client = await scope.ServiceProvider.GetRequiredService<IAIClientFactory>().CreateChatClientAsync(new AIDeployment
        {
            Name = "agent",
            ModelName = "agent",
            ClientName = connection.Source,
            ConnectionName = connection.Name,
        });

        if (afterItsScope)
        {
            await scope.DisposeAsync();
        }

        return (await client.GetResponseAsync([new ChatMessage(ChatRole.User, "Hi")], cancellationToken: TestContext.Current.CancellationToken)).Text;
    }

    /// <summary>
    /// Stores a connection of a provider, with a protected key, as the next request reads it.
    /// </summary>
    public AIProviderConnection Store(string source)
    {
        var connection = new AIProviderConnection { ItemId = ConnectionId, Name = "main", DisplayText = "Main", Source = source };
        var endpoint = new Uri(Address);
        var apiKey = Protection.CreateProtector(AIConstants.ConnectionProtectorName).Protect(StoredKey);

        // Azure AI Inference keeps the same settings as Azure OpenAI, under a name of its own.
        connection.Put(GetMetadataName(source), source == OpenAIConstants.ClientName
            ? new OpenAIConnectionMetadata { Endpoint = endpoint, ApiKey = apiKey }
            : new AzureConnectionMetadata { Endpoint = endpoint, ApiKey = apiKey, AuthenticationType = AzureAuthenticationType.ApiKey });

        connection = ReadAgain(connection);
        Connections.Entries.Add(connection);

        return connection;
    }

    /// <summary>
    /// Reads a connection as the next request reads it from the database.
    /// </summary>
    public static AIProviderConnection ReadAgain(AIProviderConnection connection)
        => JsonSerializer.Deserialize<AIProviderConnection>(JsonSerializer.Serialize(connection));

    public static string GetMetadataName(string source)
        => source switch
        {
            OpenAIConstants.ClientName => nameof(OpenAIConnectionMetadata),
            AzureOpenAIConstants.ClientName => nameof(AzureConnectionMetadata),
            _ => nameof(AzureAIInferenceConnectionMetadata),
        };

    /// <inheritdoc/>
    public ValueTask DisposeAsync()
        => _provider.DisposeAsync();

    internal sealed class ConnectionStore : InMemoryNamedSourceCatalog<AIProviderConnection>, IAIProviderConnectionStore;
}
