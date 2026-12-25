using System.Text.Json;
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
using CrestApps.OrchardCore.AI.Recipes;
using CrestApps.OrchardCore.AzureAIInference.Handlers;
using CrestApps.OrchardCore.AzureAIInference.Models;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.OpenAI.Azure.Handlers;
using CrestApps.OrchardCore.OpenAI.Handlers;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Modules;
using OrchardCore.Recipes.Models;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Handlers;

/// <summary>
/// A recipe that updates an AI provider connection keeps the stored key only while the connection stays on the server the
/// key was entered for. The handlers run through the real catalog manager, in the order the modules register them.
/// </summary>
public sealed class ProviderConnectionRecipeKeyTests
{
    private const string ConnectionId = "4qkc7h2m9x1r5t8v3w6y0z2b4d";
    private const string StoredKey = "stored-key";
    private const string SecretName = "Provider.ApiKey";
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

    /// <summary>
    /// Verifies that a secret the connection names stays with its server too, unless the recipe names it again.
    /// </summary>
    [Theory]
    [InlineData(OpenAIConstants.ClientName, OtherServer, false, null)]
    [InlineData(OpenAIConstants.ClientName, OtherServer, true, SecretName)]
    [InlineData(OpenAIConstants.ClientName, "https://ai.example.com/v2", false, SecretName)]
    [InlineData(AzureOpenAIConstants.ClientName, OtherServer, false, null)]
    [InlineData(AzureOpenAIConstants.ClientName, OtherServer, true, SecretName)]
    [InlineData(AzureOpenAIConstants.ClientName, "https://ai.example.com/v2", false, SecretName)]
    [InlineData(AzureAIInferenceConstants.ClientName, OtherServer, false, null)]
    [InlineData(AzureAIInferenceConstants.ClientName, OtherServer, true, SecretName)]
    [InlineData(AzureAIInferenceConstants.ClientName, "https://ai.example.com/v2", false, SecretName)]
    public async Task ANamedSecret_StaysWithItsServer(string source, string address, bool isNamedAgain, string expected)
    {
        // Act
        var result = await ImportAsync(source, new JsonObject { ["Endpoint"] = address }, SecretName, isNamedAgain);

        // Assert
        Assert.Equal(expected, result.SecretName);
        Assert.Null(result.ApiKey);
        Assert.Equal(expected is null ? 1 : 0, result.Warnings);
    }

    /// <summary>
    /// Verifies that a connection that changes to another provider, whose address is stored apart but whose secret has the
    /// same name, doesn't take the secret along, also when a first recipe already stored the other provider's address.
    /// </summary>
    [Theory]
    [InlineData(OpenAIConstants.ClientName, AzureOpenAIConstants.ClientName, false, false, null)]
    [InlineData(OpenAIConstants.ClientName, AzureOpenAIConstants.ClientName, true, false, null)]
    [InlineData(AzureOpenAIConstants.ClientName, AzureAIInferenceConstants.ClientName, false, false, null)]
    [InlineData(AzureAIInferenceConstants.ClientName, OpenAIConstants.ClientName, false, false, null)]
    [InlineData(AzureAIInferenceConstants.ClientName, OpenAIConstants.ClientName, true, false, null)]
    [InlineData(OpenAIConstants.ClientName, AzureOpenAIConstants.ClientName, false, true, SecretName)]
    public async Task ANamedSecret_DoesNotFollowTheConnectionToAnotherProvider(string source, string newSource, bool inTwoSteps, bool isNamedAgain, string expected)
    {
        // Arrange
        var log = new WarningCounter();
        var manager = CreateManager(CreateConnection(source, SecretName), [.. new[] { OpenAIConstants.ClientName, AzureOpenAIConstants.ClientName, AzureAIInferenceConstants.ClientName }.Select(name => CreateSettingsHandler(name, log))]);
        var properties = new JsonObject
        {
            [GetMetadataName(newSource)] = new JsonObject { ["Endpoint"] = OtherServer, ["AuthenticationType"] = nameof(AzureAuthenticationType.ApiKey) },
        };

        if (isNamedAgain)
        {
            properties[nameof(SecretReferences)] = new JsonObject { ["Names"] = new JsonObject { ["ApiKey"] = SecretName } };
        }

        // Act
        var connection = await manager.FindByIdAsync(ConnectionId, TestContext.Current.CancellationToken);

        if (inTwoSteps)
        {
            await manager.UpdateAsync(connection, new JsonObject { ["Properties"] = properties.DeepClone() }, TestContext.Current.CancellationToken);
            Assert.Equal(SecretName, connection.GetStoredSecret("ApiKey", null).SecretName);
            connection = await manager.FindByIdAsync(ConnectionId, TestContext.Current.CancellationToken);
        }

        await manager.UpdateAsync(connection, new JsonObject { ["Source"] = newSource, ["Properties"] = properties }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(newSource, connection.Source);
        Assert.Equal(expected, connection.GetStoredSecret("ApiKey", null).SecretName);
        Assert.Equal(expected is null ? 1 : 0, log.Count);
    }

    /// <summary>
    /// Verifies that an address written under a name in another letter case is a move like any other. The store reads the
    /// names in any case, so the connection is read again here as it would be on the next request.
    /// </summary>
    [Theory]
    [InlineData(OpenAIConstants.ClientName, true)]
    [InlineData(OpenAIConstants.ClientName, false)]
    [InlineData(AzureOpenAIConstants.ClientName, true)]
    [InlineData(AzureOpenAIConstants.ClientName, false)]
    [InlineData(AzureAIInferenceConstants.ClientName, true)]
    [InlineData(AzureAIInferenceConstants.ClientName, false)]
    public async Task ANamedSecret_StaysWithItsServer_WhenTheAddressIsInAnotherLetterCase(string source, bool hasStoredAddress)
    {
        // Arrange
        var stored = CreateConnection(source, SecretName);

        if (!hasStoredAddress)
        {
            stored.Properties.Remove(GetMetadataName(source));
        }

        var manager = CreateManager(ReadAgain(stored), CreateSettingsHandler(source, new WarningCounter()));
        var connection = await manager.FindByIdAsync(ConnectionId, TestContext.Current.CancellationToken);
        var data = new JsonObject
        {
            ["Properties"] = new JsonObject
            {
                [GetMetadataName(source).ToLowerInvariant()] = new JsonObject { ["endpoint"] = OtherServer, ["AuthenticationType"] = nameof(AzureAuthenticationType.ApiKey) },
            },
        };

        // Act
        await manager.UpdateAsync(connection, data, TestContext.Current.CancellationToken);
        connection = ReadAgain(connection);

        // Assert
        Assert.Equal(OtherServer, Read(connection).Address);
        Assert.Null(connection.GetStoredSecret("ApiKey", null).SecretName);
    }

    /// <summary>
    /// Verifies that a key is protected whichever way the recipe writes its name.
    /// </summary>
    [Theory]
    [InlineData(OpenAIConstants.ClientName)]
    [InlineData(AzureOpenAIConstants.ClientName)]
    [InlineData(AzureAIInferenceConstants.ClientName)]
    public async Task AKeyUnderANameInAnotherLetterCase_IsProtected(string source)
    {
        // Arrange: a connection that keeps no key yet, so nothing tells the letter case.
        var stored = CreateConnection(source, SecretName);
        stored.Properties.Remove(GetMetadataName(source));
        var manager = CreateManager(ReadAgain(stored), CreateSettingsHandler(source, new WarningCounter()));
        var connection = await manager.FindByIdAsync(ConnectionId, TestContext.Current.CancellationToken);
        var data = new JsonObject
        {
            ["Properties"] = new JsonObject
            {
                [GetMetadataName(source).ToLowerInvariant()] = new JsonObject { ["endpoint"] = OtherServer, ["apikey"] = "new-key", ["authenticationtype"] = nameof(AzureAuthenticationType.ApiKey) },
            },
        };

        // Act
        await manager.UpdateAsync(connection, data, TestContext.Current.CancellationToken);
        var (address, apiKey) = Read(ReadAgain(connection));

        // Assert
        Assert.Equal(OtherServer, address);
        Assert.Equal("new-key", _protection.CreateProtector(AIConstants.ConnectionProtectorName).Unprotect(apiKey));
    }

    /// <summary>
    /// Verifies that a key is protected when the recipe writes the properties a second time in another letter case, which
    /// the connection doesn't take.
    /// </summary>
    [Theory]
    [InlineData(OpenAIConstants.ClientName)]
    [InlineData(AzureOpenAIConstants.ClientName)]
    [InlineData(AzureAIInferenceConstants.ClientName)]
    public async Task AKeyBesideOtherPropertiesInAnotherLetterCase_IsProtected(string source)
    {
        // Arrange
        var manager = CreateManager(CreateConnection(source, SecretName), CreateSettingsHandler(source, new WarningCounter()));
        var connection = await manager.FindByIdAsync(ConnectionId, TestContext.Current.CancellationToken);
        var data = new JsonObject
        {
            ["Properties"] = new JsonObject
            {
                [GetMetadataName(source)] = new JsonObject { ["Endpoint"] = OtherServer, ["ApiKey"] = "new-key", ["AuthenticationType"] = nameof(AzureAuthenticationType.ApiKey) },
            },
            ["properties"] = new JsonObject(),
        };

        // Act
        await manager.UpdateAsync(connection, data, TestContext.Current.CancellationToken);
        var (address, apiKey) = Read(ReadAgain(connection));

        // Assert
        Assert.Equal(OtherServer, address);
        Assert.Equal("new-key", _protection.CreateProtector(AIConstants.ConnectionProtectorName).Unprotect(apiKey));
    }

    /// <summary>
    /// Verifies that the encrypted text of a key is not taken as a key: whoever has it may not know the key.
    /// </summary>
    [Theory]
    [InlineData("ApiKey", "")]
    [InlineData("apikey", "")]
    [InlineData("ApiKey", "    ")]
    public async Task AnEncryptedKeyInTheRecipe_IsLeftOut(string name, string prefix)
    {
        // Arrange
        var log = new WarningCounter();
        var manager = CreateManager(CreateConnection(OpenAIConstants.ClientName, SecretName), CreateSettingsHandler(OpenAIConstants.ClientName, log));
        var encrypted = _protection.CreateProtector(AIConstants.ConnectionProtectorName).Protect("key-of-another-record");
        var step = new AIProviderConnectionsStep(manager, Options.Create(new AIOptions()), log.For<AIProviderConnectionsStep>(), AIEndpointPolicies.PublicHosts, new PassThroughStringLocalizer<AIProfileStep>());
        var entry = new JsonObject
        {
            ["ItemId"] = ConnectionId,
            ["Source"] = OpenAIConstants.ClientName,
            ["Properties"] = new JsonObject { [nameof(OpenAIConnectionMetadata)] = new JsonObject { ["Endpoint"] = OtherServer, [name] = prefix + encrypted } },
        };

        // Act
        await step.ExecuteAsync(new RecipeExecutionContext
        {
            Name = AIProviderConnectionsStep.StepKey,
            Step = new JsonObject { ["name"] = AIProviderConnectionsStep.StepKey, ["Connections"] = new JsonArray(entry) },
        });
        var connection = await manager.FindByIdAsync(ConnectionId, TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(Read(connection).ApiKey);
        Assert.Equal(2, log.Count);
    }

    private static AIProviderConnection ReadAgain(AIProviderConnection connection)
        => JsonSerializer.Deserialize<AIProviderConnection>(JsonSerializer.Serialize(connection));

    /// <summary>
    /// Verifies that a move takes the secret the recipe names, in whichever letter case it writes the members, and never
    /// leaves the connection with its old one.
    /// </summary>
    [Fact]
    public async Task MovingTheConnection_WithANameInAnotherLetterCase_UsesTheSecretItNames()
    {
        // Arrange
        var manager = CreateManager(CreateConnection(OpenAIConstants.ClientName, SecretName), CreateSettingsHandler(OpenAIConstants.ClientName, new WarningCounter()));
        var connection = await manager.FindByIdAsync(ConnectionId, TestContext.Current.CancellationToken);

        // Act
        await manager.UpdateAsync(connection, JsonNode.Parse($$"""
            { "Properties": { "OpenAIConnectionMetadata": { "Endpoint": "{{OtherServer}}" }, "secretreferences": { "names": { "apikey": "Another.Secret" } } } }
            """), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(OtherServer, connection.GetOrCreate<OpenAIConnectionMetadata>().Endpoint.ToString());
        Assert.Equal("Another.Secret", connection.GetStoredSecret("ApiKey", null).SecretName);
    }

    /// <summary>
    /// Verifies that a recipe that moves the connection and names a secret in place of the stored key is not reported as one
    /// that forgot the key.
    /// </summary>
    [Fact]
    public async Task MovingTheConnection_ToANamedSecret_DropsTheStoredKeyWithoutAWarning()
    {
        // Arrange
        var log = new WarningCounter();
        var manager = CreateManager(CreateConnection(OpenAIConstants.ClientName, secretName: null), CreateSettingsHandler(OpenAIConstants.ClientName, log));
        var connection = await manager.FindByIdAsync(ConnectionId, TestContext.Current.CancellationToken);

        // Act
        await manager.UpdateAsync(connection, JsonNode.Parse($$"""
            { "Properties": { "OpenAIConnectionMetadata": { "Endpoint": "{{OtherServer}}" }, "SecretReferences": { "Names": { "ApiKey": "{{SecretName}}" } } } }
            """), TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(connection.GetOrCreate<OpenAIConnectionMetadata>().ApiKey);
        Assert.Equal(SecretName, connection.GetStoredSecret("ApiKey", null).SecretName);
        Assert.Equal(0, log.Count);
    }

    private static NamedSourceCatalogManager<AIProviderConnection> CreateManager(AIProviderConnection stored, params ICatalogEntryHandler<AIProviderConnection>[] settingsHandlers)
    {
        var catalog = new Mock<INamedSourceCatalog<AIProviderConnection>>();
        catalog
            .Setup(x => x.FindByIdAsync(ConnectionId, It.IsAny<CancellationToken>()))
            .Returns(() => ValueTask.FromResult(stored));

        var baseHandler = new AIProviderConnectionHandler(
            new HttpContextAccessor(),
            Options.Create(new AIOptions()),
            Mock.Of<INamedCatalog<AIProviderConnection>>(),
            Mock.Of<IClock>(),
            new PassThroughStringLocalizer<AIProviderConnectionHandler>());

        return new NamedSourceCatalogManager<AIProviderConnection>(
            catalog.Object,
            [baseHandler, .. settingsHandlers],
            NullLogger<NamedSourceCatalogManager<AIProviderConnection>>.Instance);
    }

    private async Task<ImportResult> ImportAsync(string source, JsonObject metadata, string secretName = null, bool isNamedAgain = false)
    {
        var log = new WarningCounter();
        var settingsHandler = CreateSettingsHandler(source, log);
        var manager = CreateManager(CreateConnection(source, secretName), settingsHandler);

        // The authentication type of the Azure providers falls back to the default one when a recipe leaves it out.
        metadata["AuthenticationType"] = nameof(AzureAuthenticationType.ApiKey);

        var data = new JsonObject
        {
            ["Source"] = source,
            ["Properties"] = new JsonObject { [GetMetadataName(source)] = metadata },
        };

        if (isNamedAgain)
        {
            data["Properties"][nameof(SecretReferences)] = new JsonObject { ["Names"] = new JsonObject { ["ApiKey"] = secretName } };
        }

        var connection = await manager.FindByIdAsync(ConnectionId, TestContext.Current.CancellationToken);
        await manager.UpdateAsync(connection, data, TestContext.Current.CancellationToken);

        var validating = new ValidatingContext<AIProviderConnection>(connection);
        await settingsHandler.ValidatingAsync(validating, TestContext.Current.CancellationToken);

        var (address, apiKey) = Read(connection);

        return new ImportResult(
            address,
            string.IsNullOrEmpty(apiKey) ? null : _protection.CreateProtector(AIConstants.ConnectionProtectorName).Unprotect(apiKey),
            log.Count,
            validating.Result.Succeeded,
            connection.GetStoredSecret("ApiKey", null).SecretName);
    }

    private AIProviderConnection CreateConnection(string source, string secretName)
    {
        var connection = new AIProviderConnection { ItemId = ConnectionId, Name = "main", Source = source };
        var endpoint = new Uri(CurrentAddress);
        var apiKey = secretName is null ? _protection.CreateProtector(AIConstants.ConnectionProtectorName).Protect(StoredKey) : null;
        connection.SetSecretName("ApiKey", secretName);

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

    private sealed record ImportResult(string Address, string ApiKey, int Warnings, bool IsValid, string SecretName);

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
