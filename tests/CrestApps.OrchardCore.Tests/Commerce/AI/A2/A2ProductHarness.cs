using OrchardCore.ContentManagement.Handlers;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Tests.Agent;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Commerce.AI.A2;

/// <summary>
/// A product of the type <c>Gadget</c>, never published, whose type has the Product part and the parts a test asks for,
/// behind a content manager that records what the tools save (issue #1412, commerce A2 product part tools). A copy of
/// the integrator's ProductPartToolHarness under its own name, made while that one was not in the test project yet; it
/// can be replaced by it.
/// </summary>
internal sealed class A2ProductHarness
{
    private readonly ContentTypeDefinition[] _types;

    public A2ProductHarness(params string[] partNames)
    {
        Product = new ContentItem
        {
            ContentItemId = "gadget",
            ContentItemVersionId = "gadget-v1",
            ContentType = "Gadget",
            DisplayText = "Gadget",
            Latest = true,
        };
        Product.Weld(new ProductPart { Price = 10, Currency = "USD", Sku = "GAD-1" });

        var parts = new[] { nameof(ProductPart) }
            .Concat(partNames)
            .Select(name => new ContentTypePartDefinition(name, new ContentPartDefinition(name, [], []), []))
            .ToList();

        _types =
        [
            new ContentTypeDefinition("Gadget", "Gadget", parts, new JsonObject { ["ContentTypeSettings"] = new JsonObject { ["Versionable"] = true } }),
        ];
    }

    public ContentItem Product { get; }

    public List<string> Actions { get; } = [];

    public Dictionary<string, ContentItem> Others { get; } = [];

    public ServiceProvider Build(bool signedIn = true, Func<Permission, object, bool> authorize = null, Action<ServiceCollection> configure = null)
    {
        var services = AgentToolTestContext.CreateServices(signedIn, authorize);

        var definitions = new Mock<IContentDefinitionManager>();
        definitions.Setup(manager => manager.ListTypeDefinitionsAsync()).ReturnsAsync(_types);
        definitions.Setup(manager => manager.GetTypeDefinitionAsync(It.IsAny<string>())).ReturnsAsync((string name) => _types.FirstOrDefault(type => type.Name == name));
        services.AddSingleton(definitions.Object);

        var contentManager = new Mock<IContentManager>();
        contentManager.Setup(manager => manager.GetAsync(It.IsAny<string>(), It.IsAny<VersionOptions>()))
            .ReturnsAsync((string id, VersionOptions options) => Find(id) is { } item && (item.Published || !options.IsPublished) ? item : null);
        contentManager.Setup(manager => manager.GetAsync(It.IsAny<string>()))
            .ReturnsAsync((string id, VersionOptions _) => Find(id));
        contentManager.Setup(manager => manager.UpdateAsync(It.IsAny<ContentItem>())).Callback(() => Actions.Add("update")).Returns(Task.CompletedTask);
        contentManager.Setup(manager => manager.ValidateAsync(It.IsAny<ContentItem>())).ReturnsAsync(new ContentValidateResult());
        contentManager.Setup(manager => manager.SaveDraftAsync(It.IsAny<ContentItem>())).Callback(() => Actions.Add("saveDraft")).Returns(Task.CompletedTask);
        contentManager.Setup(manager => manager.PublishAsync(It.IsAny<ContentItem>())).Callback(() => Actions.Add("publish")).ReturnsAsync(true);
        services.AddSingleton(contentManager.Object);

        var clock = new Mock<IClock>();
        clock.Setup(value => value.UtcNow).Returns(new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc));
        services.AddSingleton(clock.Object);

        configure?.Invoke(services);

        return services.BuildServiceProvider();
    }

    private ContentItem Find(string id)
        => id == Product.ContentItemId ? Product : Others.GetValueOrDefault(id);
}
