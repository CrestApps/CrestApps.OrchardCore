using System.Security.Claims;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.ContentTransfer.AI;
using CrestApps.OrchardCore.ContentTransfer.AI.Access;
using CrestApps.OrchardCore.ContentTransfer.Indexes;
using CrestApps.OrchardCore.ContentTransfer.Migrations;
using CrestApps.OrchardCore.ContentTransfer.Models;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.AI.Access;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Security.Permissions;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;
using YesSqlSession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Modules.ContentTransfer.AI;

/// <summary>
/// Who may call the content transfer tools: an import asks for the permission of its content type or its record importer,
/// an export is for the user who made it, and each list asks for the permission of its page. The entries live in a real
/// SQLite database.
/// </summary>
public sealed class ContentTransferToolAccessTests : IAsyncLifetime
{
    private const string Import = "ImportContentFromFile";
    private const string Export = "ExportContentFromFile";
    private const string List = "ListContentTransferEntries";
    private const string ManageRecords = "ManageTestRecords";

    private readonly string _path = Path.Combine(Path.GetTempPath(), $"crestapps-transfer-access-{Guid.NewGuid():N}.db");
    private IStore _store;
    private YesSqlSession _session;

    public async ValueTask InitializeAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_path};Pooling=False").SetTablePrefix("tenant1_"));
        _store.RegisterIndexes([new ContentTransferEntryIndexProvider()]);
        await _store.InitializeAsync(cancellationToken);

        await using (var session = _store.CreateSession())
        {
            var transaction = await session.BeginTransactionAsync(cancellationToken);
            var migration = new ContentTransferMigrations(_store, NullLogger<ContentTransferMigrations>.Instance)
            {
                SchemaBuilder = new SchemaBuilder(_store.Configuration, transaction),
            };

            await migration.CreateAsync();
            await transaction.CommitAsync(cancellationToken);
        }

        _session = _store.CreateSession();

        await AddEntryAsync("import", ContentTransferDirection.Import, "Product", "somebody-else");
        await AddEntryAsync("records", ContentTransferDirection.Import, "Test.Records", "somebody-else");
        await AddEntryAsync("own-export", ContentTransferDirection.Export, "Product", AgentToolTestContext.UserId);
        await AddEntryAsync("others-export", ContentTransferDirection.Export, "Product", "somebody-else");
    }

    public async ValueTask DisposeAsync()
    {
        await _session.DisposeAsync();
        _store.Dispose();

        try
        {
            File.Delete(_path);
        }
        catch (IOException)
        {
        }
    }

    [Theory]
    [InlineData(GetContentTransferEntryTool.TheName)]
    [InlineData(SetContentImportStateTool.TheName)]
    public async Task AnImport_NeedsToImportItsContentType(string toolName)
    {
        // Act & Assert
        Assert.True((await DecideAsync(toolName, Entry("import"), (permission, resource) => permission == Import && Equals(resource, "Product"))).IsAllowed);
        Assert.False((await DecideAsync(toolName, Entry("import"), (permission, resource) => permission == Import && Equals(resource, "Article"))).IsAllowed);
        Assert.False((await DecideAsync(toolName, Entry("import"), (permission, _) => permission is Export or List or ManageRecords)).IsAllowed);
    }

    [Fact]
    public async Task AnImportOfRecords_IsChangedWithThePermissionOfItsImporter_AndReadWithTheOneToImport()
    {
        // Act & Assert
        Assert.True((await DecideAsync(SetContentImportStateTool.TheName, Entry("records"), (permission, _) => permission == ManageRecords)).IsAllowed);
        Assert.False((await DecideAsync(SetContentImportStateTool.TheName, Entry("records"), (permission, _) => permission == Import)).IsAllowed);
        Assert.True((await DecideAsync(GetContentTransferEntryTool.TheName, Entry("records"), (permission, _) => permission == Import)).IsAllowed);
        Assert.False((await DecideAsync(GetContentTransferEntryTool.TheName, Entry("records"), (permission, _) => permission == ManageRecords)).IsAllowed);
    }

    [Fact]
    public async Task AnExport_IsForTheUserWhoMadeIt_WhileTheyMayExport()
    {
        // Act & Assert
        Assert.True((await DecideAsync(GetContentTransferEntryTool.TheName, Entry("own-export"), (permission, _) => permission == Export)).IsAllowed);
        Assert.False((await DecideAsync(GetContentTransferEntryTool.TheName, Entry("own-export"), (permission, _) => permission == Import)).IsAllowed);
        Assert.False((await DecideAsync(GetContentTransferEntryTool.TheName, Entry("others-export"), (_, _) => true)).IsAllowed);
    }

    [Theory]
    [InlineData(GetContentTransferEntryTool.TheName)]
    [InlineData(SetContentImportStateTool.TheName)]
    public async Task TheRefusal_IsTheSame_ForAnEntryThatDoesNotExistAndOneTheCallerMayNotUse(string toolName)
    {
        // Act
        var notAllowed = await DecideAsync(toolName, Entry("import"), (_, _) => false);
        var missing = await DecideAsync(toolName, Entry("nothing"), (_, _) => true);

        // Assert
        Assert.False(notAllowed.IsAllowed);
        Assert.False(missing.IsAllowed);
        Assert.Equal(notAllowed.Reason.Replace("'import'", "'nothing'", StringComparison.Ordinal), missing.Reason);
    }

    [Theory]
    [InlineData(null, List, true)]
    [InlineData(null, Export, false)]
    [InlineData("import", List, true)]
    [InlineData("Export", Export, true)]
    [InlineData("export", List, false)]
    [InlineData("sideways", Export, true)]
    [InlineData("sideways", Import, false)]
    public async Task ListingEntries_NeedsThePermissionOfTheListTheCallAsksFor(string direction, string held, bool expected)
    {
        // Arrange
        var arguments = direction is null ? new Dictionary<string, object>() : new() { ["direction"] = direction };

        // Act
        var decision = await DecideAsync(ListContentTransferEntriesTool.TheName, arguments, (permission, _) => permission == held);

        // Assert
        Assert.Equal(expected, decision.IsAllowed);
    }

    [Fact]
    public async Task ListingContentTypes_NeedsToImportAndExportEveryTypeOnTheList()
    {
        // Act & Assert: the list leaves out the type Secret, which allows neither.
        Assert.True((await DecideAsync(ListContentTransferTypesTool.TheName, [], (_, resource) => !Equals(resource, "Secret"))).IsAllowed);
        Assert.False((await DecideAsync(ListContentTransferTypesTool.TheName, [], (permission, _) => permission == Import)).IsAllowed);
        Assert.False((await DecideAsync(ListContentTransferTypesTool.TheName, [], (_, resource) => Equals(resource, "Product"))).IsAllowed);
    }

    [Theory]
    [InlineData(Import, "Product", true)]
    [InlineData(Export, null, true)]
    [InlineData(ManageRecords, null, true)]
    [InlineData(List, null, false)]
    public async Task AUserWhoMayTransferSomething_MayPickTheToolsOfOneEntry(string held, string contentType, bool expected)
    {
        // Arrange
        await using var services = Build((permission, resource) => permission == held && Equals(resource, contentType));
        var policy = ActivatorUtilities.CreateInstance<ContentTransferEntryPolicy>(services);

        // Act & Assert
        Assert.Equal(expected, await policy.CanOfferAsync(new ClaimsPrincipal(new ClaimsIdentity("test"))));
    }

    private static Dictionary<string, object> Entry(string entryId)
        => new() { ["entryId"] = entryId };

    private async Task<AIToolAccessDecision> DecideAsync(string toolName, Dictionary<string, object> arguments, Func<string, object, bool> authorize)
    {
        await using var services = Build(authorize);

        return await AIToolAccessTestServices.DecideAsync(toolName, services, arguments);
    }

    private ServiceProvider Build(Func<string, object, bool> authorize)
    {
        var definitions = new Mock<IContentDefinitionManager>();
        definitions.Setup(manager => manager.ListTypeDefinitionsAsync()).ReturnsAsync(
        [
            new ContentTypeDefinition("Product", "Product"),
            new ContentTypeDefinition("Article", "Article"),
            new ContentTypeDefinition("Secret", "Secret", [], new JsonObject
            {
                [nameof(ContentTypeTransferSettings)] = new JsonObject
                {
                    [nameof(ContentTypeTransferSettings.AllowBulkImport)] = false,
                    [nameof(ContentTypeTransferSettings.AllowBulkExport)] = false,
                },
            }),
        ]);

        var importer = new Mock<IContentTransferRecordImporter>();
        importer.SetupGet(value => value.Name).Returns("Test.Records");
        importer.Setup(value => value.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<IAuthorizationService>()))
            .Returns((ClaimsPrincipal user, IAuthorizationService authorizationService) => authorizationService.AuthorizeAsync(user, new Permission(ManageRecords)));

        IReadOnlyList<IContentTransferRecordImporter> allowedImporters = authorize(ManageRecords, null) ? [importer.Object] : [];
        var targets = new Mock<IContentTransferImportTargetResolver>();
        targets.Setup(resolver => resolver.FindAsync("Test.Records")).ReturnsAsync(importer.Object);
        targets.Setup(resolver => resolver.ListRecordImportersAsync(It.IsAny<ClaimsPrincipal>())).ReturnsAsync(allowedImporters);

        var services = AgentToolTestContext.CreateServices(authorize: (permission, resource) => authorize(permission.Name, resource));
        services.AddSingleton(_session);
        services.AddSingleton(definitions.Object);
        services.AddSingleton(targets.Object);

        return services.BuildServiceProvider();
    }

    private async Task AddEntryAsync(string entryId, ContentTransferDirection direction, string contentType, string owner)
    {
        await _session.SaveAsync(new ContentTransferEntry
        {
            EntryId = entryId,
            ContentType = contentType,
            Direction = direction,
            Status = ContentTransferEntryStatus.Completed,
            Owner = owner,
            UploadedFileName = entryId + ".csv",
            CreatedUtc = DateTime.UtcNow,
        }, false, collection: null, TestContext.Current.CancellationToken);
        await _session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }
}
