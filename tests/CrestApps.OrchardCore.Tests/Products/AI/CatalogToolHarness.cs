using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Products.Core.Services;
using CrestApps.OrchardCore.Tests.Agent;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.FileStorage;
using OrchardCore.Infrastructure.Html;
using OrchardCore.Media;
using OrchardCore.Modules;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;
using OrchardCore.Security.Services;

namespace CrestApps.OrchardCore.Tests.Products.AI;

/// <summary>
/// The catalog of the catalog tool tests (issue #1412, M3): the product type <c>Gadget</c> (Title, Product, HTML body, its
/// own part with the Images media field, and the Product Price part), the type <c>Plain</c> (Product part only, sold per
/// item), products kept in memory behind a content manager that records what the tools do, the store's currencies (USD,
/// EUR, JPY), a media library, roles and an HTML sanitizer that drops script tags. Not the M2 harness: this one also
/// creates, publishes, unpublishes and deletes products.
/// </summary>
internal sealed class CatalogToolHarness
{
    private readonly List<ContentTypeDefinition> _types = [];
    private int _created;

    public CatalogToolHarness(params string[] extraGadgetParts)
    {
        var gadgetParts = new List<ContentTypePartDefinition>
        {
            TypePart("TitlePart"),
            TypePart(nameof(ProductPart), new JsonObject { ["ProductPartSettings"] = new JsonObject { ["DefaultCurrency"] = "USD" } }),
            TypePart("HtmlBodyPart"),
            new("Gadget", new ContentPartDefinition("Gadget",
            [
                new ContentPartFieldDefinition(new ContentFieldDefinition("MediaField"), "Images", new JsonObject { ["MediaFieldSettings"] = new JsonObject { ["Multiple"] = true } }),
            ], []), []),
            TypePart(nameof(ProductPricePart)),
        };

        gadgetParts.AddRange(extraGadgetParts.Select(name => TypePart(name)));

        _types.Add(new ContentTypeDefinition("Gadget", "Gadget", gadgetParts, Versionable()));
        _types.Add(new ContentTypeDefinition("Plain", "Plain", [TypePart(nameof(ProductPart), new JsonObject { ["ProductPartSettings"] = new JsonObject { ["SalesMode"] = (int)ProductSalesMode.PerItem } })], Versionable()));
        _types.Add(new ContentTypeDefinition("Article", "Article", [TypePart("TitlePart")], Versionable()));

        Product = Add("gadget", "Gadget", "Gadget", new ProductPart { Price = 10m, Currency = "USD", Sku = "GAD-1" });
    }

    public ContentItem Product { get; }

    public Dictionary<string, ContentItem> Items { get; } = new(StringComparer.Ordinal);

    public List<string> Actions { get; } = [];

    public HashSet<string> MediaFiles { get; } = new(StringComparer.Ordinal) { "products/gadget.jpg", "products/gadget-side.jpg" };

    public ContentValidateResult Validation { get; set; } = new();

    public ContentItem Add(string id, string type, string title, ProductPart product = null, bool published = false)
    {
        var item = new ContentItem
        {
            ContentItemId = id,
            ContentItemVersionId = id + "-v1",
            ContentType = type,
            DisplayText = title,
            Latest = true,
            Published = published,
        };

        if (product is not null)
        {
            item.Weld(product);
        }

        Items[id] = item;

        return item;
    }

    public ServiceProvider Build(bool signedIn = true, Func<Permission, object, bool> authorize = null, Action<ServiceCollection> configure = null)
    {
        var services = AgentToolTestContext.CreateServices(signedIn, authorize);

        var definitions = new Mock<IContentDefinitionManager>();
        definitions.Setup(manager => manager.ListTypeDefinitionsAsync()).ReturnsAsync(() => _types);
        definitions.Setup(manager => manager.GetTypeDefinitionAsync(It.IsAny<string>())).ReturnsAsync((string name) => _types.Find(type => type.Name == name));
        services.AddSingleton(definitions.Object);

        var contentManager = new Mock<IContentManager>();
        contentManager.Setup(manager => manager.GetAsync(It.IsAny<string>(), It.IsAny<VersionOptions>()))
            .ReturnsAsync((string id, VersionOptions options) => Items.TryGetValue(id, out var item) && (item.Published || !options.IsPublished) ? item : null);
        contentManager.Setup(manager => manager.GetAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<VersionOptions>()))
            .ReturnsAsync((IEnumerable<string> ids, VersionOptions _) => ids.Where(Items.ContainsKey).Select(id => Items[id]).ToList());
        contentManager.Setup(manager => manager.NewAsync(It.IsAny<string>()))
            .ReturnsAsync((string type) => new ContentItem { ContentType = type, ContentItemId = $"new-{++_created}", ContentItemVersionId = $"new-{_created}-v1", Latest = true });
        contentManager.Setup(manager => manager.CreateAsync(It.IsAny<ContentItem>(), It.IsAny<VersionOptions>()))
            .Callback((ContentItem item, VersionOptions _) =>
            {
                Actions.Add("create");
                Items[item.ContentItemId] = item;
            })
            .ReturnsAsync(true);
        contentManager.Setup(manager => manager.UpdateAsync(It.IsAny<ContentItem>())).Callback(() => Actions.Add("update")).Returns(Task.CompletedTask);
        contentManager.Setup(manager => manager.ValidateAsync(It.IsAny<ContentItem>())).ReturnsAsync(() => Validation);
        contentManager.Setup(manager => manager.SaveDraftAsync(It.IsAny<ContentItem>())).Callback(() => Actions.Add("saveDraft")).Returns(Task.CompletedTask);
        contentManager.Setup(manager => manager.PublishAsync(It.IsAny<ContentItem>()))
            .Callback((ContentItem item) =>
            {
                Actions.Add("publish");
                item.Published = true;
            })
            .ReturnsAsync(true);
        contentManager.Setup(manager => manager.UnpublishAsync(It.IsAny<ContentItem>()))
            .Callback((ContentItem item) =>
            {
                Actions.Add("unpublish");
                item.Published = false;
            })
            .ReturnsAsync(true);
        contentManager.Setup(manager => manager.RemoveAsync(It.IsAny<ContentItem>()))
            .Callback((ContentItem item) =>
            {
                Actions.Add("remove");
                Items.Remove(item.ContentItemId);
            })
            .ReturnsAsync(true);
        services.AddSingleton(contentManager.Object);

        var currencies = new Mock<IProductCurrencyProvider>();
        currencies.Setup(provider => provider.FindByCodeAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string code, CancellationToken _) => code is "USD" or "EUR" or "JPY" ? new CurrencyDefinition { CurrencyCode = code, DisplayName = code } : null);
        services.AddSingleton(currencies.Object);

        var media = new Mock<IMediaFileStore>();
        media.Setup(store => store.GetFileInfoAsync(It.IsAny<string>()))
            .ReturnsAsync((string path) => MediaFiles.Contains(path) ? Mock.Of<IFileStoreEntry>() : null);
        services.AddSingleton(media.Object);

        var sanitizer = new Mock<IHtmlSanitizerService>();
        sanitizer.Setup(service => service.Sanitize(It.IsAny<string>()))
            .Returns((string html) => System.Text.RegularExpressions.Regex.Replace(html, "<script.*?</script>", string.Empty, System.Text.RegularExpressions.RegexOptions.Singleline));
        services.AddSingleton(sanitizer.Object);

        var roles = new Mock<IRoleService>();
        roles.Setup(service => service.GetRolesAsync()).ReturnsAsync(() => new[] { "Administrator", "Wholesale", "Anonymous" }.Select(name => Mock.Of<IRole>(role => role.RoleName == name)).ToList());
        services.AddSingleton(roles.Object);

        var clock = new Mock<IClock>();
        clock.Setup(value => value.UtcNow).Returns(new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc));
        services.AddSingleton(clock.Object);

        configure?.Invoke(services);

        return services.BuildServiceProvider();
    }

    private static ContentTypePartDefinition TypePart(string name, JsonObject settings = null)
        => new(name, new ContentPartDefinition(name, [], []), settings ?? []);

    private static JsonObject Versionable()
        => new() { ["ContentTypeSettings"] = new JsonObject { ["Versionable"] = true } };

    /// <summary>
    /// Reads a JSON result, or fails with the text the tool returned.
    /// </summary>
    public static JsonElement Read(string result)
    {
        Assert.True(result.StartsWith('{'), result);

        return AgentToolTestContext.ReadJson(result);
    }
}
