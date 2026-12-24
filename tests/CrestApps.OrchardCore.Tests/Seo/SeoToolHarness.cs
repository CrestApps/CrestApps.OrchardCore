using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Seo.Audits;
using CrestApps.OrchardCore.Seo.Services;
using CrestApps.OrchardCore.Tests.Agent;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.ContentManagement.Routing;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Seo;

/// <summary>
/// The services the SEO Expert's tools use, with a site at https://www.example.com, content items kept in memory and
/// content types that have pages.
/// </summary>
internal sealed class SeoToolHarness
{
    public SeoToolHarness(Func<Permission, object, bool> authorize = null)
    {
        Services = AgentToolTestContext.CreateServices(authorize: authorize);

        SiteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(() => Site);
        // Like the real site service, loading gives a copy to change, and only saving it changes the site.
        SiteService.Setup(service => service.LoadSiteSettingsAsync()).ReturnsAsync(() => Copy(Site));
        SiteService.Setup(service => service.UpdateSiteSettingsAsync(It.IsAny<ISite>()))
            .Callback((ISite site) => Site = Copy((SiteSettings)site))
            .Returns(Task.CompletedTask);

        ContentDefinitionManager.Setup(manager => manager.ListTypeDefinitionsAsync()).ReturnsAsync(() => Types);
        ContentDefinitionManager.Setup(manager => manager.GetTypeDefinitionAsync(It.IsAny<string>()))
            .ReturnsAsync((string name) => Types.FirstOrDefault(type => type.Name == name));

        ContentManager.Setup(manager => manager.GetAsync(It.IsAny<string>(), It.IsAny<VersionOptions>()))
            .ReturnsAsync((string id, VersionOptions options) => Find(id, options));
        ContentManager.Setup(manager => manager.ValidateAsync(It.IsAny<ContentItem>())).ReturnsAsync(new ContentValidateResult());
        ContentManager.Setup(manager => manager.PopulateAspectAsync(It.IsAny<IContent>(), It.IsAny<ContentItemMetadata>()))
            .ReturnsAsync(new ContentItemMetadata());

        Services.AddSingleton(SiteService.Object);
        Services.AddSingleton(ContentDefinitionManager.Object);
        Services.AddSingleton(ContentManager.Object);
        Services.AddSingleton(Autoroute.Object);
        Services.AddSingleton(Session.Object);
        Services.AddSingleton(ShellSettings);
        Services.AddSingleton(Mock.Of<LinkGenerator>());
        Services.AddSingleton<ContentItemUrlResolver>();
        Services.AddSingleton(provider => new SeoAuditService(
            Checks,
            null,
            provider.GetRequiredService<ContentItemUrlResolver>(),
            null,
            ContentDefinitionManager.Object,
            SiteService.Object,
            Session.Object,
            Mock.Of<IClock>(),
            NullLogger<SeoAuditService>.Instance));
    }

    public ServiceCollection Services { get; }

    public SiteSettings Site { get; private set; } = new() { BaseUrl = "https://www.example.com", SiteName = "Contoso" };

    private static SiteSettings Copy(SiteSettings site)
        => new()
        {
            BaseUrl = site.BaseUrl,
            SiteName = site.SiteName,
            HomeRoute = site.HomeRoute,
            Properties = (JsonObject)site.Properties.DeepClone(),
        };

    public ShellSettings ShellSettings { get; } = new();

    public Mock<ISiteService> SiteService { get; } = new();

    public Mock<IContentDefinitionManager> ContentDefinitionManager { get; } = new();

    public Mock<IContentManager> ContentManager { get; } = new();

    public Mock<IAutorouteEntries> Autoroute { get; } = new();

    public Mock<ISession> Session { get; } = new();

    public List<ContentTypeDefinition> Types { get; } = [];

    public List<ISeoCheck> Checks { get; } = [];

    /// <summary>
    /// Gets the published versions, by content item id.
    /// </summary>
    public Dictionary<string, ContentItem> Published { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets the latest versions, by content item id; the published version when there is no draft.
    /// </summary>
    public Dictionary<string, ContentItem> Latest { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Adds a content type with an Autoroute part and the parts given.
    /// </summary>
    public SeoToolHarness AddPageType(string name, params ContentTypePartDefinition[] parts)
    {
        Types.Add(new ContentTypeDefinition(name, name, [Part("AutoroutePart"), .. parts], []));

        return this;
    }

    /// <summary>
    /// Adds a published content item.
    /// </summary>
    public ContentItem AddItem(string id, string contentType, bool published = true)
    {
        var item = new ContentItem
        {
            ContentItemId = id,
            ContentItemVersionId = id + "-v1",
            ContentType = contentType,
            DisplayText = "Spring sale",
            Published = published,
            Latest = true,
        };

        if (published)
        {
            Published[id] = item;
        }

        Latest[id] = item;

        return item;
    }

    public void AddCheck(string id)
    {
        var check = new Mock<ISeoCheck>();
        check.SetupGet(value => value.Id).Returns(id);
        check.SetupGet(value => value.Title).Returns(new LocalizedString(id, "Check " + id));
        check.SetupGet(value => value.Category).Returns(SeoCheckCategory.Content);
        check.SetupGet(value => value.Severity).Returns(SeoCheckSeverity.Major);
        check.SetupGet(value => value.Lenses).Returns(SeoLens.Seo);
        Checks.Add(check.Object);
    }

    public ServiceProvider Build()
        => Services.BuildServiceProvider();

    public static ContentTypePartDefinition Part(string name, JsonObject settings = null)
        => new(name, new ContentPartDefinition(name), settings ?? []);

    public static Task<string> InvokeAsync(AIFunction tool, IServiceProvider services, Dictionary<string, object> arguments = null)
        => AgentToolTestContext.InvokeAsync(tool, services, arguments);

    private ContentItem Find(string id, VersionOptions options)
    {
        if (id is null)
        {
            return null;
        }

        return options.IsPublished
            ? Published.GetValueOrDefault(id)
            : Latest.GetValueOrDefault(id);
    }
}
