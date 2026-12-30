using System.ComponentModel.DataAnnotations;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Agent.Contents;
using CrestApps.OrchardCore.Tests.Utilities;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Builders;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Json;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Agent.Contents;

/// <summary>
/// A call of createOrUpdateContentItem that fails saves nothing, and leaves alone what the other tools of the same chat turn
/// save. They share one session, so this runs on a real SQLite store.
/// </summary>
public sealed class CreateOrUpdateContentToolSessionTests : IAsyncLifetime
{
    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"save-content-tool-{Guid.NewGuid():N}.db");
    private readonly Mock<IContentManager> _contentManager = new();
    private IStore _store;

    public async ValueTask InitializeAsync()
    {
        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_databasePath};Pooling=False"));

        await _store.InitializeAsync(TestContext.Current.CancellationToken);

        _store.RegisterIndexes([new ContentItemIndexProvider()]);

        await using (var connection = _store.Configuration.ConnectionFactory.CreateConnection())
        {
            await connection.OpenAsync(TestContext.Current.CancellationToken);
            await using var transaction = await connection.BeginTransactionAsync(TestContext.Current.CancellationToken);
            await new SchemaBuilder(_store.Configuration, transaction).CreateMapIndexTableAsync<ContentItemIndex>(table => table
                    .Column<string>("ContentItemId", column => column.WithLength(26))
                    .Column<string>("ContentItemVersionId", column => column.WithLength(26))
                    .Column<bool>("Published")
                    .Column<bool>("Latest")
                    .Column<string>("ContentType", column => column.WithLength(255))
                    .Column<DateTime>("ModifiedUtc")
                    .Column<DateTime>("PublishedUtc")
                    .Column<DateTime>("CreatedUtc")
                    .Column<string>("Owner", column => column.WithLength(255))
                    .Column<string>("Author", column => column.WithLength(255))
                    .Column<string>("DisplayText", column => column.WithLength(255)));
            await transaction.CommitAsync(TestContext.Current.CancellationToken);
        }

        await using var session = _store.CreateSession();

        foreach (var contentItemId in new[] { "article-1", "article-2" })
        {
            await session.SaveAsync(new ContentItem { ContentItemId = contentItemId, ContentType = "Article", DisplayText = "Stored", Latest = true }, cancellationToken: TestContext.Current.CancellationToken);
        }

        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, _databasePath);

        return ValueTask.CompletedTask;
    }

    [Theory]
    [InlineData("""{ "ContentItemId": "article-2", "ContentType": "Article", "DisplayText": "Not valid" }""", "Unable to update the content item")]
    [InlineData("""{ "ContentType": "Article", "DisplayText": "Not valid", "BagPart": { "ContentItems": [{ "ContentItemId": "article-2", "ContentType": "Article", "DisplayText": "Pulled in" }] } }""", "Unable to create the content item")]
    [InlineData("""{ "ContentItemId": "article-2", "ContentType": "Article", "DisplayText": "Changed", "BagPart": { "ContentItems": [{ "ContentType": "Missing" }] } }""", "Nothing was saved")]
    public async Task ACallThatFails_SavesNothing_AndKeepsTheCallsBeforeAndAfterIt(string contentItem, string expected)
    {
        // Arrange
        await using (var session = _store.CreateSession())
        {
            using var services = CreateServices(session);

            // Act
            var before = await SaveAsync(services, """{ "ContentItemId": "article-1", "ContentType": "Article", "DisplayText": "Saved before" }""");
            var failed = await SaveAsync(services, contentItem);

            // Assert
            Assert.Contains("successfully published", before, StringComparison.Ordinal);
            Assert.StartsWith(expected, failed, StringComparison.Ordinal);
            Assert.Equal(["Saved before", "Stored"], await ReadAsync(session));
            _contentManager.Verify(manager => manager.GetAsync("article-2", VersionOptions.DraftRequired), Times.Never);

            // Act: the call is made again with a valid content item, and the chat turn ends.
            var retried = await SaveAsync(services, """{ "ContentItemId": "article-2", "ContentType": "Article", "DisplayText": "Retried" }""");
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);

            Assert.Contains("successfully published", retried, StringComparison.Ordinal);
        }

        await using var nextSession = _store.CreateSession();

        Assert.Equal(["Saved before", "Retried"], await ReadAsync(nextSession));
    }

    [Fact]
    public async Task AContentItemThatItsUpdateMakesInvalid_SavesNothing_AndKeepsTheCallBeforeIt()
    {
        // Arrange
        await using var session = _store.CreateSession();
        using var services = CreateServices(session);

        // Act
        await SaveAsync(services, """{ "ContentItemId": "article-2", "ContentType": "Article", "DisplayText": "Saved before" }""");
        var result = await SaveAsync(services, """{ "ContentItemId": "article-1", "ContentType": "Article", "DisplayText": "Not valid after the update" }""");
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);

        // Assert
        Assert.StartsWith("Unable to update the content item", result, StringComparison.Ordinal);
        _contentManager.Verify(manager => manager.PublishAsync(It.IsAny<ContentItem>()), Times.Once);

        await using var nextSession = _store.CreateSession();

        Assert.Equal(["Stored", "Saved before"], await ReadAsync(nextSession));
    }

    [Theory]
    [InlineData("""{ "ContentType": "Article", "DisplayText": "Stored" }""", false, true, false)]
    [InlineData("""{ "ContentType": "Article", "DisplayText": "Stored" }""", true, true, true)]
    [InlineData("""{ "ContentType": "Article", "DisplayText": "Another" }""", false, true, true)]
    [InlineData("""{ "ContentType": "Article", "DisplayText": "Stored" }""", false, false, true)]
    public async Task ANewContentItemWithTheTitleOfAnother_IsMadeOnlyWhenTheSiteNeedsBoth(string contentItem, bool createAnother, bool mayEdit, bool expected)
    {
        // Arrange: a caller who may not change the other item is told nothing about it.
        await using var session = _store.CreateSession();
        using var services = CreateServices(session, mayEdit: mayEdit);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new CreateOrUpdateContentTool(), services, new()
        {
            ["contentItem"] = contentItem,
            ["createAnother"] = createAnother,
        });

        // Assert
        Assert.True(expected == result.Contains("successfully published", StringComparison.Ordinal), result);
        Assert.Equal(!expected, result.StartsWith("Nothing was saved: there is already a 'Article' with the title 'Stored', with the ID 'article-", StringComparison.Ordinal));
        _contentManager.Verify(manager => manager.PublishAsync(It.IsAny<ContentItem>()), expected ? Times.Once : Times.Never);
    }

    [Fact]
    public async Task ANewContentItem_KeepsWhatItsValidationChanges()
    {
        // Arrange
        await using var session = _store.CreateSession();
        using var services = CreateServices(session);

        // Act
        await SaveAsync(services, """{ "ContentType": "Article", "DisplayText": "lower case" }""");

        // Assert
        _contentManager.Verify(manager => manager.PublishAsync(It.Is<ContentItem>(contentItem => contentItem.DisplayText == "LOWER CASE")), Times.Once);
    }

    [Fact]
    public async Task APayloadThatIsRefused_AsksForNoDraft()
    {
        // Arrange
        await using var session = _store.CreateSession();
        using var services = CreateServices(session, isAccepted: false);

        // Act
        var result = await SaveAsync(services, """{ "ContentItemId": "article-1", "ContentType": "Article", "Unknown": { } }""");

        // Assert
        Assert.StartsWith("The provided content item JSON could not be mapped completely.", result, StringComparison.Ordinal);
        _contentManager.Verify(manager => manager.GetAsync(It.IsAny<string>(), VersionOptions.DraftRequired), Times.Never);
    }

    private static async Task<string> SaveAsync(IServiceProvider services, string contentItem)
        => await AgentToolTestContext.InvokeAsync(new CreateOrUpdateContentTool(), services, new()
        {
            ["contentItem"] = contentItem,
        });

    // The titles of the two articles.
    private static async Task<string[]> ReadAsync(ISession session)
    {
        var contentItems = await session.Query<ContentItem>().ListAsync(TestContext.Current.CancellationToken);

        return contentItems.OrderBy(contentItem => contentItem.ContentItemId, StringComparer.Ordinal).Select(contentItem => contentItem.DisplayText).ToArray();
    }

    private ServiceProvider CreateServices(ISession session, bool isAccepted = true, bool mayEdit = true)
    {
        var article = new ContentTypeDefinitionBuilder().WithName("Article").WithPart("BagPart").Build();
        var definitions = new Mock<IContentDefinitionManager>();
        definitions.Setup(manager => manager.GetTypeDefinitionAsync("Article")).ReturnsAsync(article);

        async Task<ContentItem> FindAsync(string contentItemId)
            => (await session.Query<ContentItem>().ListAsync()).FirstOrDefault(contentItem => contentItem.ContentItemId == contentItemId);

        _contentManager
            .Setup(manager => manager.GetAsync(It.IsAny<string>(), VersionOptions.Latest))
            .Returns((string contentItemId, VersionOptions _) => FindAsync(contentItemId));
        _contentManager
            .Setup(manager => manager.GetAsync(It.IsAny<string>(), VersionOptions.DraftRequired))
            .Returns(async (string contentItemId, VersionOptions _) =>
            {
                // Asking for a required draft queues it to be saved.
                var contentItem = await FindAsync(contentItemId);

                if (contentItem is not null)
                {
                    await session.SaveAsync(contentItem);
                }

                return contentItem;
            });
        _contentManager
            .Setup(manager => manager.NewAsync("Article"))
            .ReturnsAsync(() => new ContentItem { ContentItemId = "article-3", ContentType = "Article" });
        _contentManager
            .Setup(manager => manager.UpdateAsync(It.IsAny<ContentItem>()))
            .Returns((ContentItem contentItem) =>
            {
                if (contentItem.DisplayText == "Not valid after the update")
                {
                    contentItem.DisplayText = "Not valid";
                }

                return session.SaveAsync(contentItem);
            });
        _contentManager
            .Setup(manager => manager.PublishAsync(It.IsAny<ContentItem>()))
            .Returns(async (ContentItem contentItem) =>
            {
                await session.SaveAsync(contentItem);

                return true;
            });
        _contentManager
            .Setup(manager => manager.ValidateAsync(It.IsAny<ContentItem>()))
            .Returns(async (ContentItem contentItem) =>
            {
                // A handler that queries the session writes what is queued to the transaction.
                await session.FlushAsync();

                var result = new ContentValidateResult();

                if (contentItem.DisplayText == "Not valid")
                {
                    result.Fail(new ValidationResult("The title is not valid."));
                }

                // As the handler of the countries does with their code.
                if (contentItem.DisplayText == "lower case")
                {
                    contentItem.DisplayText = "LOWER CASE";
                }

                return result;
            });
        _contentManager
            .Setup(manager => manager.PopulateAspectAsync(It.IsAny<IContent>(), It.IsAny<ContentItemMetadata>()))
            .ReturnsAsync((IContent _, ContentItemMetadata metadata) => metadata);

        var services = AgentToolTestContext.CreateServices(authorize: (_, resource) => mayEdit || resource is not ContentItem { ContentItemId: "article-1" or "article-2" });

        services.AddLogging();
        services.AddSingleton(session);
        services.AddSingleton(_contentManager.Object);
        services.AddSingleton(definitions.Object);
        services.AddSingleton(new Mock<LinkGenerator>().Object);
        services.AddSingleton<IContentItemPayloadAssistanceService>(new PayloadAssistanceService(isAccepted));
        services.AddSingleton(new ContentItemPreparationService(_contentManager.Object, definitions.Object, [], Options.Create(new DocumentJsonSerializerOptions())));

        return services.BuildServiceProvider();
    }

    private sealed class PayloadAssistanceService(bool isAccepted) : IContentItemPayloadAssistanceService
    {
        public ValueTask<ContentItemPayloadValidationResult> ValidateAsync(
            ContentTypeDefinition contentDefinition,
            JsonNode inputNode,
            CancellationToken cancellationToken = default)
            => ValueTask.FromResult(isAccepted
                ? ContentItemPayloadValidationResult.Success
                : new ContentItemPayloadValidationResult(false, ["The payload was refused."], [], "Use the schema."));

        public ValueTask<string> GetGuidanceAsync(ContentTypeDefinition contentDefinition, CancellationToken cancellationToken = default)
            => ValueTask.FromResult("Use the schema.");
    }
}
