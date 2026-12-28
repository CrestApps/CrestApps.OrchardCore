using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.DataSources;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core.Handlers;
using CrestApps.OrchardCore.AI.Core.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace CrestApps.OrchardCore.Tests.Modules.AI.DataSources;

/// <summary>
/// The credentials of an AI data source that a recipe or the API gives in clear text are stored protected, as the editors
/// store them. The handlers run through the real manager, in the order they are registered.
/// </summary>
public sealed class AIDataSourceSecretsHandlerTests
{
    private readonly EphemeralDataProtectionProvider _protection = new();

    private IDataProtector Protector
        => _protection.CreateProtector(AIDataSourceProtectionConstants.SourceSecretPurpose);

    public static TheoryData<string, string, string> Credentials => new()
    {
        { AIDataSourceSourceTypes.AzureAISearch, nameof(AzureAISearchSourceMetadata), "ApiKey" },
        { AIDataSourceSourceTypes.Elasticsearch, nameof(ElasticsearchSourceMetadata), "Password" },
        { AIDataSourceSourceTypes.Elasticsearch, nameof(ElasticsearchSourceMetadata), "ApiKey" },
        { AIDataSourceSourceTypes.Elasticsearch, nameof(ElasticsearchSourceMetadata), "Base64ApiKey" },
        { AIDataSourceSourceTypes.PostgreSQL, nameof(PostgreSQLSourceMetadata), "ConnectionString" },
    };

    [Theory]
    [MemberData(nameof(Credentials))]
    public async Task ACredentialInClearText_IsStoredProtected_AndAProtectedOneStaysAsItIs(string source, string metadata, string name)
    {
        // Arrange
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddHttpContextAccessor()
            .AddCoreAIDataSourceRag()
            .BuildServiceProvider();
        await using var scope = services.CreateAsyncScope();
        var manager = new DefaultAIDataSourceManager(
            Mock.Of<IAIDataSourceStore>(),
            [.. scope.ServiceProvider.GetServices<ICatalogEntryHandler<AIDataSource>>(), new AIDataSourceSecretsHandler(_protection)],
            NullLogger<DefaultAIDataSourceManager>.Instance);

        // Act
        var dataSource = await manager.NewAsync(source, Give("first"), TestContext.Current.CancellationToken);
        var created = Read();
        await manager.UpdateAsync(dataSource, Give("second"), TestContext.Current.CancellationToken);
        var updated = Read();
        await manager.UpdateAsync(dataSource, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("first", Protector.Unprotect(created));
        Assert.Equal("second", Protector.Unprotect(updated));
        Assert.Equal(updated, Read());

        JsonObject Give(string value)
            => new() { ["DisplayText"] = "Docs", ["Properties"] = new JsonObject { [metadata] = new JsonObject { [name] = value } } };

        string Read()
            => JsonSerializer.SerializeToNode(dataSource.Properties[metadata])[name].GetValue<string>();
    }

    [Fact]
    public void TheHandler_RunsAfterTheGivenSettingsAreCopied()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        new CrestApps.OrchardCore.AI.DataSources.Startup().ConfigureServices(services);

        // Assert
        var handlers = services
            .Where(service => service.ServiceType == typeof(ICatalogEntryHandler<AIDataSource>))
            .Select(service => service.ImplementationType?.Name)
            .ToList();
        Assert.True(handlers.IndexOf("AIDataSourceCatalogHandler") >= 0);
        Assert.True(handlers.IndexOf(nameof(AIDataSourceSecretsHandler)) > handlers.IndexOf("AIDataSourceCatalogHandler"));
    }
}
