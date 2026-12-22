using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.AzureAIInference;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.OpenAI;
using CrestApps.Core.AI.OpenAI.Azure;
using CrestApps.Core.AI.OpenAI.Models;
using CrestApps.Core.Azure.Models;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Handlers;
using CrestApps.OrchardCore.AzureAIInference.Handlers;
using CrestApps.OrchardCore.AzureAIInference.Models;
using CrestApps.OrchardCore.OpenAI.Azure.Handlers;
using CrestApps.OrchardCore.OpenAI.Handlers;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Handlers;

/// <summary>
/// A recipe that updates an AI provider connection keeps the stored key only while the connection stays on the server the
/// key was entered for. The handlers run through the real catalog manager, in the order the modules register them.
/// </summary>
public sealed class ProviderConnectionRecipeKeyTests
{
    private const string ConnectionId = "4qkc7h2m9x1r5t8v3w6y0z2b4d";
    private const string StoredKey = "stored-key";
    private const string CurrentAddress = "https://ai.example.com/v1";
    private const string OtherServer = "https://other.example.net/v1";

    private readonly EphemeralDataProtectionProvider _protection = new();

    [Theory]
    [InlineData(OpenAIConstants.ClientName)]
    [InlineData(AzureOpenAIConstants.ClientName)]
    [InlineData(AzureAIInferenceConstants.ClientName)]
    public async Task MovingTheConnection_WithoutAKey_RemovesTheStoredKey_AndReportsIt(string source)
    {
        // Act
        var result = await ImportAsync(source, new JsonObject { ["Endpoint"] = OtherServer });

        // Assert
        Assert.Null(result.ApiKey);
        Assert.Equal(OtherServer, result.Address);
        Assert.Equal(1, result.Warnings);
        Assert.False(result.IsValid);
    }

    [Theory]
    [InlineData(OpenAIConstants.ClientName)]
    [InlineData(AzureOpenAIConstants.ClientName)]
    [InlineData(AzureAIInferenceConstants.ClientName)]
    public async Task MovingTheConnection_WithTheBlankKeyOfAnExport_RemovesTheStoredKey(string source)
    {
        // Act
        var result = await ImportAsync(source, new JsonObject { ["Endpoint"] = OtherServer, ["ApiKey"] = string.Empty });

        // Assert
        Assert.True(string.IsNullOrEmpty(result.ApiKey));
        Assert.Equal(1, result.Warnings);
    }

    [Theory]
    [InlineData(OpenAIConstants.ClientName, null)]
    [InlineData(OpenAIConstants.ClientName, "")]
    [InlineData(AzureOpenAIConstants.ClientName, null)]
    [InlineData(AzureOpenAIConstants.ClientName, "")]
    [InlineData(AzureAIInferenceConstants.ClientName, null)]
    [InlineData(AzureAIInferenceConstants.ClientName, "")]
    public async Task ChangingOnlyThePath_KeepsTheStoredKey(string source, string exportedKey)
    {
        // Arrange: null leaves the key out, and an export writes it blank.
        var metadata = new JsonObject { ["Endpoint"] = "https://ai.example.com/v2" };

        if (exportedKey is not null)
        {
            metadata["ApiKey"] = exportedKey;
        }

        // Act
        var result = await ImportAsync(source, metadata);

        // Assert
        Assert.Equal(StoredKey, result.ApiKey);
        Assert.Equal("https://ai.example.com/v2", result.Address);
        Assert.Equal(0, result.Warnings);
        Assert.True(result.IsValid);
    }

    [Theory]
    [InlineData(OpenAIConstants.ClientName)]
    [InlineData(AzureOpenAIConstants.ClientName)]
    [InlineData(AzureAIInferenceConstants.ClientName)]
    public async Task MovingTheConnection_WithItsKey_SavesTheNewKey(string source)
    {
        // Act
        var result = await ImportAsync(source, new JsonObject { ["Endpoint"] = OtherServer, ["ApiKey"] = "new-key" });

        // Assert
        Assert.Equal("new-key", result.ApiKey);
        Assert.Equal(0, result.Warnings);
        Assert.True(result.IsValid);
    }

    private async Task<ImportResult> ImportAsync(string source, JsonObject metadata)
    {
        var stored = CreateConnection(source);
        var catalog = new Mock<INamedSourceCatalog<AIProviderConnection>>();
        catalog
            .Setup(x => x.FindByIdAsync(ConnectionId, It.IsAny<CancellationToken>()))
            .Returns(() => ValueTask.FromResult(stored));

        var log = new WarningCounter();
        var baseHandler = new AIProviderConnectionHandler(
            new HttpContextAccessor(),
            Options.Create(new AIOptions()),
            Mock.Of<INamedCatalog<AIProviderConnection>>(),
            Mock.Of<IClock>(),
            new PassThroughStringLocalizer<AIProviderConnectionHandler>());
        var settingsHandler = CreateSettingsHandler(source, log);
        var manager = new NamedSourceCatalogManager<AIProviderConnection>(
            catalog.Object,
            [baseHandler, settingsHandler],
            NullLogger<NamedSourceCatalogManager<AIProviderConnection>>.Instance);

        // The authentication type of the Azure providers falls back to the default one when a recipe leaves it out.
        metadata["AuthenticationType"] = nameof(AzureAuthenticationType.ApiKey);

        var data = new JsonObject
        {
            ["Source"] = source,
            ["Properties"] = new JsonObject { [GetMetadataName(source)] = metadata },
        };

        var connection = await manager.FindByIdAsync(ConnectionId, TestContext.Current.CancellationToken);
        await manager.UpdateAsync(connection, data, TestContext.Current.CancellationToken);

        var validating = new ValidatingContext<AIProviderConnection>(connection);
        await settingsHandler.ValidatingAsync(validating, TestContext.Current.CancellationToken);

        var (address, apiKey) = Read(connection);

        return new ImportResult(
            address,
            string.IsNullOrEmpty(apiKey) ? null : _protection.CreateProtector(AIConstants.ConnectionProtectorName).Unprotect(apiKey),
            log.Count,
            validating.Result.Succeeded);
    }

    private AIProviderConnection CreateConnection(string source)
    {
        var connection = new AIProviderConnection { ItemId = ConnectionId, Name = "main", Source = source };
        var endpoint = new Uri(CurrentAddress);
        var apiKey = _protection.CreateProtector(AIConstants.ConnectionProtectorName).Protect(StoredKey);

        switch (source)
        {
            case OpenAIConstants.ClientName:
                connection.Put(new OpenAIConnectionMetadata { Endpoint = endpoint, ApiKey = apiKey });

                break;
            case AzureOpenAIConstants.ClientName:
                connection.Put(new AzureConnectionMetadata { Endpoint = endpoint, ApiKey = apiKey, AuthenticationType = AzureAuthenticationType.ApiKey });

                break;
            default:
                connection.Put(new AzureAIInferenceConnectionMetadata { Endpoint = endpoint, ApiKey = apiKey, AuthenticationType = AzureAuthenticationType.ApiKey });

                break;
        }

        return connection;
    }

    private ICatalogEntryHandler<AIProviderConnection> CreateSettingsHandler(string source, WarningCounter log)
    {
        return source switch
        {
            OpenAIConstants.ClientName => new OpenAIProviderConnectionSettingsHandler(_protection, log.For<OpenAIProviderConnectionSettingsHandler>(), new PassThroughStringLocalizer<OpenAIProviderConnectionHandler>()),
            AzureOpenAIConstants.ClientName => new AzureOpenAIConnectionSettingsHandler(_protection, log.For<AzureOpenAIConnectionSettingsHandler>(), new PassThroughStringLocalizer<AzureOpenAIConnectionHandler>()),
            _ => new AzureAIInferenceConnectionSettingsHandler(_protection, log.For<AzureAIInferenceConnectionSettingsHandler>(), new PassThroughStringLocalizer<AzureAIInferenceConnectionHandler>()),
        };
    }

    private static string GetMetadataName(string source)
    {
        return source switch
        {
            OpenAIConstants.ClientName => nameof(OpenAIConnectionMetadata),
            AzureOpenAIConstants.ClientName => nameof(AzureConnectionMetadata),
            _ => nameof(AzureAIInferenceConnectionMetadata),
        };
    }

    private static (string Address, string ApiKey) Read(AIProviderConnection connection)
    {
        if (connection.Source == OpenAIConstants.ClientName)
        {
            var openAI = connection.GetOrCreate<OpenAIConnectionMetadata>();

            return (openAI.Endpoint?.ToString(), openAI.ApiKey);
        }

        var azure = connection.Source == AzureOpenAIConstants.ClientName
            ? connection.GetOrCreate<AzureConnectionMetadata>()
            : connection.GetOrCreate<AzureAIInferenceConnectionMetadata>();

        return (azure.Endpoint?.ToString(), azure.ApiKey);
    }

    private sealed record ImportResult(string Address, string ApiKey, int Warnings, bool IsValid);

    private sealed class WarningCounter
    {
        public int Count { get; private set; }

        public ILogger<T> For<T>()
            => new CountingLogger<T>(this);

        private sealed class CountingLogger<T> : ILogger<T>
        {
            private readonly WarningCounter _counter;

            public CountingLogger(WarningCounter counter)
            {
                _counter = counter;
            }

            public IDisposable BeginScope<TState>(TState state)
                where TState : notnull
                => null;

            public bool IsEnabled(LogLevel logLevel)
                => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter)
            {
                if (logLevel == LogLevel.Warning)
                {
                    _counter.Count++;
                }
            }
        }
    }
}
