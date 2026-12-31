using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.AI.Mcp;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.OrchardCore.AI.Mcp.Handlers;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Protocol;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Contents;
using OrchardCore.Contents.Security;
using OrchardCore.Json;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Mcp;

/// <summary>
/// SEC-A14: the content-type resource lists the published items of a type a page at a time, against a YesSql store on
/// SQLite. It leaves out the items the caller may not view, and because it filters a page after reading it, it says
/// when more items may follow so a short page is not taken for the last one. Issue #1793: it also says at which address,
/// so a resource whose path has no <c>{page}</c> lists every page too. A page that shows the caller none of its items names
/// the next page as well, so a caller who may view only some items reaches them.
/// </summary>
public sealed class ContentByTypeResourceListTests : IAsyncLifetime
{
    private const string AddressPrefix = "content-type://r1/";
    private const string EmptyPage = "This page has no items you can view.";

    private readonly string _path = Path.Combine(Path.GetTempPath(), $"crestapps-mcp-content-{Guid.NewGuid():N}.db");
    private IStore _store;

    public async ValueTask InitializeAsync()
    {
        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_path};Pooling=False"));
        _store.RegisterIndexes([new ContentItemIndexProvider()]);
        await _store.InitializeAsync(TestContext.Current.CancellationToken);

        await using var session = _store.CreateSession();
        var transaction = await session.BeginTransactionAsync(TestContext.Current.CancellationToken);
        var schemaBuilder = new SchemaBuilder(_store.Configuration, transaction);

        await schemaBuilder.CreateMapIndexTableAsync<ContentItemIndex>(table => table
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

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, _path);

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task AnItemTheCallerMayNotView_IsLeftOut()
    {
        // Arrange
        await SaveAsync(Item("open-1", minutesAgo: 1), Item("secret-1", minutesAgo: 2), Item("open-2", minutesAgo: 3));

        // Act
        var text = await ReadAsync(page: null, deniedIds: ["secret-1"]);

        // Assert
        Assert.Contains("open-1", text, StringComparison.Ordinal);
        Assert.Contains("open-2", text, StringComparison.Ordinal);
        Assert.DoesNotContain("secret-1", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task APageThatIsNotTheLast_SaysWhichPageToReadNext_EvenWhenItemsWereLeftOut()
    {
        // Arrange: one page and one more item; one item of the first page is left out.
        await SaveAsync(Items(ContentByTypeResourceTypeHandler.PageSize + 1));

        // Act
        var first = await ReadAsync(page: null, deniedIds: ["item-005"]);
        var last = await ReadAsync(page: "2", deniedIds: ["item-005"]);

        // Assert
        Assert.Contains("page 2", first, StringComparison.Ordinal);
        Assert.Contains("item-050", last, StringComparison.Ordinal);
        Assert.DoesNotContain("page 3", last, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{contentType}", "Article")]
    [InlineData("{ContentType}", "Article")]
    [InlineData("{section}/{contentType}", "news%20%26%20more/Article")]
    [InlineData("{contentType}/{page}", "Article/1")]
    [InlineData("{page}/{contentType}", "1/Article")]
    public async Task TheAddressOfTheNextPage_ReadsTheRestOfALongType(string path, string firstAddress)
    {
        // Arrange: one page and one more item.
        await SaveAsync(Items(ContentByTypeResourceTypeHandler.PageSize + 1));

        // Act
        var first = await ReadAddressAsync(path, AddressPrefix + firstAddress);
        var last = await ReadAddressAsync(path, NextAddress(first));

        // Assert
        Assert.Equal(ContentByTypeResourceTypeHandler.PageSize, Ids(first).Length);
        Assert.DoesNotContain("item-050", Ids(first));
        Assert.Equal(["item-050"], Ids(last));
        Assert.Single(last.Contents);
    }

    [Fact]
    public async Task APathWithNoPlaceForAPage_GetsNoAddress_AndNamesThePageVariable()
    {
        // Arrange
        await SaveAsync(Items(ContentByTypeResourceTypeHandler.PageSize + 1));

        // Act
        var result = await ReadAddressAsync("list/{contentType}/all", AddressPrefix + "list/Article/all");

        // Assert
        var next = NextPageText(result);
        Assert.Contains("{page}", next, StringComparison.Ordinal);
        Assert.DoesNotContain(AddressPrefix, next, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{contentType}", "Article", 0)]
    [InlineData("{contentType}", "Article?page=1", 0)]
    [InlineData("{contentType}", "Article?page=2", ContentByTypeResourceTypeHandler.PageSize)]
    [InlineData("{contentType}/{page}", "Article/2", ContentByTypeResourceTypeHandler.PageSize)]
    public async Task TheItemsAreTheFirstContent_AndNothingElseIsInIt(string path, string address, int skipped)
    {
        // Arrange
        var items = Items(ContentByTypeResourceTypeHandler.PageSize + 1);
        await SaveAsync(items);

        // Act
        var result = await ReadAddressAsync(path, AddressPrefix + address);

        // Assert: the JSON a client reads is the serialized items, byte for byte, under the address of the resource.
        var stored = await LoadAsync(items.Skip(skipped).Take(ContentByTypeResourceTypeHandler.PageSize));
        var content = Assert.IsType<TextResourceContents>(result.Contents[0]);
        Assert.Equal("application/json", content.MimeType);
        Assert.Equal(AddressPrefix + path, content.Uri);
        Assert.Equal(JsonSerializer.Serialize(stored, new DocumentJsonSerializerOptions().SerializerOptions), content.Text);
    }

    [Fact]
    public async Task APageInTheQuery_StillLeavesOutAnItemTheCallerMayNotView()
    {
        // Arrange
        await SaveAsync(Items(ContentByTypeResourceTypeHandler.PageSize + 2));

        // Act
        var result = await ReadAddressAsync("{contentType}", AddressPrefix + "Article?page=2", deniedIds: ["item-050"]);

        // Assert
        Assert.Equal(["item-051"], Ids(result));
    }

    [Theory]
    [InlineData("{contentType}", "Article?culture=fr")]
    [InlineData("{contentType}", "Article?culture=fr&page=2")]
    [InlineData("{page}/{contentType}", "1/Article?page=2")]
    [InlineData("list/{contentType}/all", "list/Article?page=2/all")]
    public async Task AnyOtherQuery_IsPartOfTheTypeName_AsBefore(string path, string address)
    {
        // Arrange
        await SaveAsync(Items(ContentByTypeResourceTypeHandler.PageSize + 1));

        // Act
        var result = await ReadAddressAsync(path, AddressPrefix + address);

        // Assert
        Assert.Empty(Ids(result));
        Assert.Equal(EmptyPage, NextPageText(result));
    }

    [Fact]
    public async Task TheLastPageACallerMayAskFor_SaysTheListEndsThere_WhenItemsAreLeft()
    {
        // Arrange: 200 pages and one more item.
        await SaveAsync(Items((ContentByTypeResourceTypeHandler.PageSize * 200) + 1));

        // Act
        var result = await ReadAddressAsync("{contentType}", AddressPrefix + "Article?page=200");

        // Assert
        var next = NextPageText(result);
        Assert.Equal(ContentByTypeResourceTypeHandler.PageSize, Ids(result).Length);
        Assert.Contains("ends at page 200", next, StringComparison.Ordinal);
        Assert.DoesNotContain(AddressPrefix, next, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{contentType}", "Article", 55, true)]
    [InlineData("{contentType}", "Article", 55, false)]
    [InlineData("{contentType}", "Article", 110, true)]
    [InlineData("{contentType}/{page}", "Article/1", 55, true)]
    [InlineData("{contentType}/{page}", "Article/1", 55, false)]
    [InlineData("{contentType}/{page}", "Article/1", 110, true)]
    public async Task ACallerWhoMayViewOneItem_ReachesIt_ByTheAddressesOfThePagesThatShowNone(string path, string firstAddress, int visible, bool isOwner)
    {
        // Arrange: a type whose first item the caller may view is on the second or the third page, because it is their own
        // or because a rule of each item hides the others.
        var items = Items(120);
        var visibleId = items[visible].ContentItemId;
        items[visible].Owner = "caller";
        await SaveAsync(items);
        var caller = User("caller");
        var authorization = isOwner
            ? Authorization([CommonPermissions.ViewOwnContent.Name])
            : Authorization([CommonPermissions.ViewContent.Name], hidden: item => item.ContentItemId != visibleId);

        // Act
        var result = await ReadAddressAsync(path, AddressPrefix + firstAddress, authorization, caller);
        var emptyPages = 0;

        while (Ids(result).Length == 0)
        {
            emptyPages++;
            Assert.StartsWith($"More items of this type follow: read page {emptyPages + 1} at ", NextPageText(result), StringComparison.Ordinal);
            result = await ReadAddressAsync(path, NextAddress(result), authorization, caller);
        }

        // Assert
        Assert.Equal([visibleId], Ids(result));
        Assert.Equal(visible / ContentByTypeResourceTypeHandler.PageSize, emptyPages);
    }

    [Theory]
    [InlineData("{contentType}", "Empty")]
    [InlineData("{contentType}", "Artcle")]
    [InlineData("{contentType}", "Article?page=3")]
    [InlineData("{contentType}", "Article?page=2")]
    [InlineData("{contentType}/{page}", "Empty/1")]
    [InlineData("{contentType}/{page}", "Artcle/1")]
    [InlineData("{contentType}/{page}", "Article/3")]
    [InlineData("{contentType}/{page}", "Article/2")]
    public async Task APageWithoutItems_NamesNoNextPage_WhenNoneFollow(string path, string address)
    {
        // Arrange: a type with only a draft, a name that no type has, a page after the last one, and a last page whose item
        // is hidden.
        var draft = Item("draft", minutesAgo: 0, "Empty");
        draft.Published = false;
        await SaveAsync([draft, .. Items(ContentByTypeResourceTypeHandler.PageSize + 1)]);

        // Act
        var result = await ReadAddressAsync(path, AddressPrefix + address, deniedIds: ["item-050"]);

        // Assert
        Assert.Empty(Ids(result));
        Assert.Equal(EmptyPage, NextPageText(result));
    }

    [Theory]
    [InlineData(100, 60, "Article?page=2", false)]
    [InlineData(101, 60, "Article?page=2", true)]
    [InlineData(50, 10, "Article", false)]
    [InlineData(51, 10, "Article", true)]
    public async Task APageThatShowsAnItem_SaysExactlyWhetherMoreFollow(int count, int visible, string address, bool moreFollow)
    {
        // Arrange: one item of the page is the caller's own.
        var items = Items(count);
        items[visible].Owner = "caller";
        await SaveAsync(items);

        // Act
        var result = await ReadAddressAsync("{contentType}", AddressPrefix + address, Authorization([CommonPermissions.ViewOwnContent.Name]), User("caller"));

        // Assert
        Assert.Equal(["item-0" + visible.ToString(CultureInfo.InvariantCulture)], Ids(result));
        Assert.Equal(moreFollow ? 2 : 1, result.Contents.Count);

        if (moreFollow)
        {
            Assert.StartsWith("More items of this type follow: read page ", NextPageText(result), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task ALineBreakInTheType_DoesNotReachTheLog()
    {
        // Arrange
        var log = new RecordingLogger();

        // Act
        await ReadAddressAsync("{contentType}", AddressPrefix + "Article%0D%0AA%20second%20line", Authorization([]), User("caller"), log);

        // Assert
        Assert.Equal(2, log.Messages.Count);
        Assert.All(log.Messages, message =>
        {
            Assert.Contains("Article", message, StringComparison.Ordinal);
            Assert.DoesNotContain('\r', message);
            Assert.DoesNotContain('\n', message);
        });
    }

    // Reads an address as the MCP server does: the library matches it to the resource's own address first.
    private Task<ReadResourceResult> ReadAddressAsync(string path, string address, params string[] deniedIds)
        => ReadAddressAsync(path, address, AllowAllExcept(deniedIds), User("caller"));

    private async Task<ReadResourceResult> ReadAddressAsync(string path, string address, IAuthorizationService authorization, ClaimsPrincipal caller, ILogger<ContentByTypeResourceTypeHandler> logger = null)
    {
        var template = AddressPrefix + path;
        Assert.True(McpResourceUri.TryMatch(template, address, out var variables), $"'{address}' is not an address of '{template}'.");

        return await ReadAsync(template, variables, authorization, caller, logger);
    }

    private static string Address(string format, string contentType)
        => AddressPrefix + format.Replace("{0}", contentType, StringComparison.Ordinal);

    private static string NextAddress(ReadResourceResult result)
    {
        var text = NextPageText(result);
        var start = text.IndexOf(AddressPrefix, StringComparison.Ordinal);
        Assert.True(start >= 0, $"No address in '{text}'.");

        return text.Substring(start);
    }

    private static string NextPageText(ReadResourceResult result)
    {
        Assert.Equal(2, result.Contents.Count);
        var content = Assert.IsType<TextResourceContents>(result.Contents[1]);
        Assert.Equal("text/plain", content.MimeType);

        return content.Text;
    }

    private static string[] Ids(ReadResourceResult result)
    {
        using var document = JsonDocument.Parse(Assert.IsType<TextResourceContents>(result.Contents[0]).Text);

        return [.. document.RootElement.EnumerateArray().Select(item => item.GetProperty("ContentItemId").GetString())];
    }

    private async Task<string> ReadAsync(string page, string[] deniedIds)
    {
        var variables = new Dictionary<string, string> { ["contentType"] = "Article" };

        if (page is not null)
        {
            variables["page"] = page;
        }

        var result = await ReadAsync("content://Article", variables, AllowAllExcept(deniedIds), User("caller"));

        return string.Concat(result.Contents.OfType<TextResourceContents>().Select(content => content.Text));
    }

    private async Task<ReadResourceResult> ReadAsync(
        string template,
        IReadOnlyDictionary<string, string> variables,
        IAuthorizationService authorization,
        ClaimsPrincipal caller,
        ILogger<ContentByTypeResourceTypeHandler> logger = null)
    {
        await using var session = _store.CreateSession();

        var handler = new ContentByTypeResourceTypeHandler(
            session,
            authorization,
            new ServiceCollection().AddCaller(caller).BuildServiceProvider(),
            Options.Create(new DocumentJsonSerializerOptions()),
            logger ?? NullLogger<ContentByTypeResourceTypeHandler>.Instance);

        return await handler.ReadAsync(
            new McpResource { ItemId = "r1", Resource = new Resource { Uri = template, Name = "articles" } },
            variables,
            TestContext.Current.CancellationToken);
    }

    private static ClaimsPrincipal User(string id)
        => new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, id)], "Api"));

    private static IAuthorizationService AllowAllExcept(string[] deniedIds)
    {
        var authorization = new Mock<IAuthorizationService>();
        authorization
            .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync((ClaimsPrincipal _, object resource, IEnumerable<IAuthorizationRequirement> _) =>
                resource is ContentItem item && deniedIds.Contains(item.ContentItemId) ? AuthorizationResult.Failed() : AuthorizationResult.Success());

        return authorization.Object;
    }

    // Orchard Core's own authorization: its content type handler, which asks again for the type's and the owner's variant,
    // with the permissions a role would grant, and a rule that hides single items.
    private static IAuthorizationService Authorization(string[] granted, Func<ContentItem, bool> hidden = null)
    {
        return new ServiceCollection()
            .AddLogging()
            .AddOptions()
            .AddAuthorizationCore()
            .AddSingleton<IPermissionGrantingService, DefaultPermissionGrantingService>()
            .AddScoped<IAuthorizationHandler>(services => new RoleHandler(services.GetRequiredService<IPermissionGrantingService>(), granted, hidden))
            .AddScoped<IAuthorizationHandler, ContentTypeAuthorizationHandler>()
            .BuildServiceProvider()
            .CreateScope()
            .ServiceProvider
            .GetRequiredService<IAuthorizationService>();
    }

    private async Task<List<ContentItem>> LoadAsync(IEnumerable<ContentItem> items)
    {
        await using var session = _store.CreateSession();
        var stored = await session.Query<ContentItem>().ListAsync(TestContext.Current.CancellationToken);
        var byId = stored.ToDictionary(item => item.ContentItemId);

        return [.. items.Select(item => byId[item.ContentItemId])];
    }

    private async Task SaveAsync(params ContentItem[] items)
    {
        await using var session = _store.CreateSession();

        foreach (var item in items)
        {
            await session.SaveAsync(item, cancellationToken: TestContext.Current.CancellationToken);
        }

        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private static ContentItem[] Items(int count, string contentType = "Article")
        => [.. Enumerable.Range(0, count).Select(index => Item("item-" + index.ToString("D3", CultureInfo.InvariantCulture), minutesAgo: index, contentType))];

    private static ContentItem Item(string id, int minutesAgo, string contentType = "Article")
        => new()
        {
            ContentItemId = id,
            ContentItemVersionId = id + "-v",
            ContentType = contentType,
            Owner = "author",
            Published = true,
            Latest = true,
            PublishedUtc = new DateTime(2026, 11, 1, 12, 0, 0, DateTimeKind.Utc).AddMinutes(-minutesAgo),
        };

    private sealed class RoleHandler : AuthorizationHandler<PermissionRequirement>
    {
        private readonly IPermissionGrantingService _grantingService;
        private readonly Claim[] _granted;
        private readonly Func<ContentItem, bool> _hidden;

        public RoleHandler(
            IPermissionGrantingService grantingService,
            string[] granted,
            Func<ContentItem, bool> hidden)
        {
            _grantingService = grantingService;
            _granted = [.. granted.Select(name => new Claim(Permission.ClaimType, name))];
            _hidden = hidden;
        }

        protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
        {
            if (context.Resource is ContentItem item && _hidden?.Invoke(item) == true)
            {
                context.Fail();
            }
            else if (_grantingService.IsGranted(requirement, _granted))
            {
                context.Succeed(requirement);
            }

            return Task.CompletedTask;
        }
    }

    private sealed class RecordingLogger : ILogger<ContentByTypeResourceTypeHandler>
    {
        public List<string> Messages { get; } = [];

        public IDisposable BeginScope<TState>(TState state)
            => null;

        public bool IsEnabled(LogLevel logLevel)
            => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter)
            => Messages.Add(formatter(state, exception));
    }
}
