using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.DataSources;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.DataSources.Recipes;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Recipes.Models;

namespace CrestApps.OrchardCore.Tests.Modules.AI.DataSources;

/// <summary>
/// A recipe that updates an AI data source keeps the stored credentials only while the data source stays on the server they
/// were entered for. The step runs with the real manager and with CrestApps.Core's own handler, which replaces the stored
/// settings with the recipe's.
/// </summary>
public sealed class AIDataSourceRecipeKeyTests
{
    private const string DataSourceId = "7m3bvt8c5d1e6f0gh2j4k2xq7a";
    private const string Stored = "stored-protected";
    private const string ElasticsearchAddress = "https://search.example.com:9200/a";
    private const string AzureAddress = "https://own.search.windows.net";
    private const string OtherServer = "https://other.example.net";
    private const string CloudId = "main:ZXhhbXBsZS5jb20kYWJj";

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(Stored)]
    public async Task AzureAISearch_MovingWithoutANewKey_RemovesTheStoredKey_AndReportsIt(string exportedKey)
    {
        // Act: an export carries the stored key as it is saved, which is not entering it again.
        var (metadata, warnings) = await ImportAzureAsync(OtherServer, exportedKey);

        // Assert
        Assert.True(string.IsNullOrEmpty(metadata.ApiKey));
        Assert.Equal(OtherServer, metadata.Endpoint);
        Assert.Contains("ApiKey", Assert.Single(warnings), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task AzureAISearch_OnTheSameServer_KeepsTheStoredKey(string exportedKey)
    {
        // Act
        var (metadata, warnings) = await ImportAzureAsync(AzureAddress + "/", exportedKey);

        // Assert
        Assert.Equal(Stored, metadata.ApiKey);
        Assert.Equal(AzureAddress + "/", metadata.Endpoint);
        Assert.Empty(warnings);
    }

    [Fact]
    public async Task AzureAISearch_MovingWithItsKey_SavesTheNewKey()
    {
        // Act
        var (metadata, warnings) = await ImportAzureAsync(OtherServer, "new-key");

        // Assert
        Assert.Equal("new-key", metadata.ApiKey);
        Assert.Empty(warnings);
    }

    [Theory]
    [InlineData("Password")]
    [InlineData("ApiKey")]
    [InlineData("Base64ApiKey")]
    public async Task Elasticsearch_KeepsEachCredentialOnItsServerOnly(string credential)
    {
        // Arrange
        var stored = SelfManaged(ElasticsearchAddress, credential, Stored);

        // Act
        var (kept, keptWarnings) = await ImportElasticsearchAsync(stored, SelfManaged("https://search.example.com:9200/b", credential, null));
        var (moved, movedWarnings) = await ImportElasticsearchAsync(stored, SelfManaged(OtherServer, credential, null));
        var (replaced, replacedWarnings) = await ImportElasticsearchAsync(stored, SelfManaged(OtherServer, credential, "new"));

        // Assert
        Assert.Equal(Stored, Read(kept, credential));
        Assert.Empty(keptWarnings);
        Assert.True(string.IsNullOrEmpty(Read(moved, credential)));
        Assert.Contains(credential, Assert.Single(movedWarnings), StringComparison.Ordinal);
        Assert.Equal("new", Read(replaced, credential));
        Assert.Empty(replacedWarnings);
    }

    [Theory]
    [InlineData(CloudId, true)]
    [InlineData("main:b3RoZXIuZXhhbXBsZSRhYmM=", false)]
    public async Task Elasticsearch_TreatsTheCloudIdAsAnAddress(string cloudId, bool keeps)
    {
        // Act
        var (metadata, warnings) = await ImportElasticsearchAsync(Cloud(CloudId, Stored), Cloud(cloudId, null));

        // Assert
        Assert.Equal(keeps ? Stored : null, metadata.ApiKey);
        Assert.Equal(keeps ? 0 : 1, warnings.Count);
    }

    [Fact]
    public async Task ARecipeWithoutSettings_ChangesNoCredential()
    {
        // Arrange
        var dataSource = CreateDataSource(AIDataSourceSourceTypes.AzureAISearch);
        dataSource.Put(new AzureAISearchSourceMetadata { Endpoint = AzureAddress, ApiKey = Stored });

        // Act
        var warnings = await ImportAsync(dataSource, properties: null);

        // Assert
        Assert.Equal(Stored, dataSource.GetOrCreate<AzureAISearchSourceMetadata>().ApiKey);
        Assert.Equal("Renamed", dataSource.DisplayText);
        Assert.Empty(warnings);
    }

    private static async Task<(AzureAISearchSourceMetadata Metadata, List<string> Warnings)> ImportAzureAsync(string endpoint, string apiKey)
    {
        var dataSource = CreateDataSource(AIDataSourceSourceTypes.AzureAISearch);
        dataSource.Put(new AzureAISearchSourceMetadata
        {
            Endpoint = AzureAddress,
            AuthenticationType = AzureAISearchSourceMetadata.ApiKeyAuthenticationType,
            IndexName = "hotels",
            ApiKey = Stored,
        });

        var metadata = new JsonObject
        {
            ["Endpoint"] = endpoint,
            ["AuthenticationType"] = AzureAISearchSourceMetadata.ApiKeyAuthenticationType,
            ["IndexName"] = "hotels",
        };

        // Null leaves the key out.
        if (apiKey is not null)
        {
            metadata["ApiKey"] = apiKey;
        }

        var warnings = await ImportAsync(dataSource, new JsonObject { [nameof(AzureAISearchSourceMetadata)] = metadata });

        return (dataSource.GetOrCreate<AzureAISearchSourceMetadata>(), warnings);
    }

    private static async Task<(ElasticsearchSourceMetadata Metadata, List<string> Warnings)> ImportElasticsearchAsync(JsonObject stored, JsonObject incoming)
    {
        var dataSource = CreateDataSource(AIDataSourceSourceTypes.Elasticsearch);
        dataSource.Properties[nameof(ElasticsearchSourceMetadata)] = stored.DeepClone();

        var warnings = await ImportAsync(dataSource, new JsonObject { [nameof(ElasticsearchSourceMetadata)] = incoming });

        return (dataSource.GetOrCreate<ElasticsearchSourceMetadata>(), warnings);
    }

    private static async Task<List<string>> ImportAsync(AIDataSource dataSource, JsonObject properties)
    {
        var store = new Mock<IAIDataSourceStore>();
        store
            .Setup(x => x.FindByIdAsync(DataSourceId, It.IsAny<CancellationToken>()))
            .Returns(() => ValueTask.FromResult(dataSource));

        await using var services = new ServiceCollection()
            .AddLogging()
            .AddHttpContextAccessor()
            .AddCoreAIDataSourceRag()
            .BuildServiceProvider();
        await using var scope = services.CreateAsyncScope();

        var manager = new DefaultAIDataSourceManager(
            store.Object,
            scope.ServiceProvider.GetServices<ICatalogEntryHandler<AIDataSource>>(),
            NullLogger<DefaultAIDataSourceManager>.Instance);

        var options = new AIDataSourceSourceOptions();
        options.AddOrUpdate(dataSource.Source, new LocalizedString(dataSource.Source, dataSource.Source), new LocalizedString(dataSource.Source, dataSource.Source));

        var logger = new RecordingLogger<AIDataSourceStep>();
        var step = new AIDataSourceStep(manager, Options.Create(options), logger, new PassThroughStringLocalizer<AIDataSourceStep>());
        var entry = new JsonObject
        {
            ["ItemId"] = DataSourceId,
            ["Source"] = dataSource.Source,
            ["DisplayText"] = "Renamed",
        };

        if (properties is not null)
        {
            entry["Properties"] = properties;
        }

        await step.ExecuteAsync(new RecipeExecutionContext
        {
            Name = AIDataSourceStep.StepKey,
            Step = new JsonObject
            {
                ["name"] = AIDataSourceStep.StepKey,
                ["DataSources"] = new JsonArray(entry),
            },
        });

        store.Verify(x => x.UpdateAsync(dataSource, It.IsAny<CancellationToken>()), Times.Once);

        return logger.At(LogLevel.Warning).ToList();
    }

    private static AIDataSource CreateDataSource(string source)
        => new()
        {
            ItemId = DataSourceId,
            Source = source,
            DisplayText = "Hotels",
            AIKnowledgeBaseIndexProfileName = "knowledge",
            ContentFieldName = "content",
        };

    private static JsonObject SelfManaged(string url, string credential, string value)
    {
        var metadata = new JsonObject
        {
            ["EnvironmentType"] = ElasticsearchSourceMetadata.SelfManagedEnvironmentType,
            ["Url"] = url,
            ["IndexName"] = "hotels",
        };

        if (value is not null)
        {
            metadata[credential] = value;
        }

        return metadata;
    }

    private static JsonObject Cloud(string cloudId, string apiKey)
    {
        var metadata = new JsonObject
        {
            ["EnvironmentType"] = ElasticsearchSourceMetadata.CloudHostedEnvironmentType,
            ["CloudId"] = cloudId,
            ["AuthenticationType"] = ElasticsearchSourceMetadata.ApiKeyAuthenticationType,
            ["IndexName"] = "hotels",
        };

        if (apiKey is not null)
        {
            metadata["ApiKey"] = apiKey;
        }

        return metadata;
    }

    private static string Read(ElasticsearchSourceMetadata metadata, string credential)
    {
        return credential switch
        {
            "Password" => metadata.Password,
            "ApiKey" => metadata.ApiKey,
            _ => metadata.Base64ApiKey,
        };
    }
}
