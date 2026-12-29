using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Text.Json.Nodes;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Models;
using CrestApps.OrchardCore.SiteResources;
using CrestApps.OrchardCore.SiteResources.Models;
using CrestApps.OrchardCore.SiteResources.Services;
using CrestApps.OrchardCore.Tests.AgenticCommerce;
using CrestApps.OrchardCore.Tests.DataConnectors;
using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.ThemeDesigner;
using CrestApps.OrchardCore.ThemeDesigner.Indexes;
using CrestApps.OrchardCore.ThemeDesigner.Migrations;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using CrestApps.OrchardCore.ThemeDesigner.Storage;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Environment.Cache;
using OrchardCore.Liquid;
using OrchardCore.ResourceManagement;
using OrchardCore.Security.Permissions;
using OrchardCore.Templates.Models;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;
using ISession = YesSql.ISession;
using LiquidPermissions = OrchardCore.Liquid.Permissions;
using TemplateOverridesManager = OrchardCore.Templates.Services.TemplateOverridesManager;

namespace CrestApps.OrchardCore.Tests.ThemeDesigner;

/// <summary>
/// The Theme Designer's services over the site's own templates and resources kept in memory, and the profiles in a real
/// SQLite store.
/// </summary>
internal sealed class ThemeDesignHarness : IAsyncDisposable
{
    public const string UserId = "designer-1";

    public const string CompleteLayout =
        """
        <html><head>{% resources type: "Meta" %}{% resources type: "HeadLink" %}{% resources type: "Stylesheet" %}{% resources type: "HeadScript" %}</head>
        <body>{% render_body %}{% resources type: "FootScript" %}</body></html>
        """;

    /// <summary>
    /// What a designer needs to change everything.
    /// </summary>
    public static readonly Permission[] Everything =
    [
        ThemeDesignerPermissions.ManageTemplates,
        ThemeDesignerPermissions.ManageAdminTemplates,
        LiquidPermissions.ManageLiquidTemplates,
        SiteResourcesPermissions.ManageSiteResources,
    ];

    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"theme-designer-{Guid.NewGuid():N}.db");
    private readonly InMemoryDocumentManager<ThemePublishedProfileDocument> _published = new();
    private readonly InMemoryDocumentManager<ThemeDesignUserStatesDocument> _states = new();
    private readonly Mock<INamedCatalogManager<SiteResource>> _resourceManager = new();
    private readonly Mock<IResourceManager> _orchardResources = new();
    private readonly SignedInHttpContextAccessor _httpContextAccessor = new();

    private IStore _store;
    private int _nextResourceId;

    private ThemeDesignHarness()
    {
        IEnumerable<string> noErrors = [];
        Liquid.Setup(liquid => liquid.Validate(It.IsAny<string>(), out noErrors)).Returns(true);

        // The resources the modules and the theme define.
        _orchardResources
            .Setup(manager => manager.FindResource(It.Is<RequireSettings>(settings => settings.Name == "bootstrap")))
            .Returns(new ResourceDefinition(new ResourceManifest(), "stylesheet", "bootstrap"));

        _resourceManager.Setup(manager => manager.NewAsync(It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new SiteResource { ItemId = $"resource-{++_nextResourceId}" });
        _resourceManager.Setup(manager => manager.FindByNameAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns<string, CancellationToken>((name, _) => ValueTask.FromResult(GetLiveResource(name)?.Clone()));
        _resourceManager.Setup(manager => manager.CreateAsync(It.IsAny<SiteResource>(), It.IsAny<CancellationToken>()))
            .Returns<SiteResource, CancellationToken>((resource, _) => new ValueTask(StoreAsync(resource)));
        _resourceManager.Setup(manager => manager.UpdateAsync(It.IsAny<SiteResource>(), It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()))
            .Returns<SiteResource, JsonNode, CancellationToken>((resource, _, _) => new ValueTask(StoreAsync(resource)));
        _resourceManager.Setup(manager => manager.DeleteAsync(It.IsAny<SiteResource>(), It.IsAny<CancellationToken>()))
            .Returns<SiteResource, CancellationToken>(async (resource, _) =>
            {
                var document = await Resources.GetOrCreateMutableAsync(null);
                var removed = document.Records.Remove(resource.ItemId);
                await Resources.UpdateAsync(document);

                return removed;
            });
    }

    public InMemoryDocumentManager<TemplatesDocument> Templates { get; } = new();

    public InMemoryDocumentManager<AdminTemplatesDocument> AdminTemplates { get; } = new();

    public InMemoryDocumentManager<DictionaryDocument<SiteResource>> Resources { get; } = new();

    public InMemoryDocumentManager<TemplateOverridesDocument> Overrides { get; } = new();

    public Mock<ILiquidTemplateManager> Liquid { get; } = new();

    /// <summary>
    /// A rule another module adds to the site resources: what is wrong with one, or null.
    /// </summary>
    public Func<SiteResource, string> AddedRule { get; set; }

    public ISession Session { get; private set; }

    public Mock<ITagCache> TagCache { get; } = new();

    public ThemeProfileStore Store { get; private set; }

    public ThemeProfileManager Profiles { get; private set; }

    public ThemeProfileItemManager Items { get; private set; }

    public ThemeProfilePublisher Publisher { get; private set; }

    /// <summary>
    /// The profile the tests change, unless they name another one.
    /// </summary>
    public string ProfileId { get; private set; }

    public static async Task<ThemeDesignHarness> CreateAsync()
    {
        var harness = new ThemeDesignHarness();

        harness._store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={harness._databasePath};Pooling=False"));
        harness._store.RegisterIndexes(
            [new ThemeProfileIndexProvider(), new ThemeProfileVersionIndexProvider(), new ThemeProfileItemVersionIndexProvider()],
            ThemeDesignerStorage.CollectionName);

        await harness._store.InitializeAsync();
        await harness._store.InitializeCollectionAsync(ThemeDesignerStorage.CollectionName);

        await using (var session = harness._store.CreateSession())
        {
            var transaction = await session.BeginTransactionAsync();

            await new ThemeProfileMigrations { SchemaBuilder = new SchemaBuilder(harness._store.Configuration, transaction) }.CreateAsync();
            await transaction.CommitAsync();
        }

        harness.Session = harness._store.CreateSession();
        harness.SignInWith(Everything);
        harness.ProfileId = await harness.CreateProfileAsync("Standard");

        return harness;
    }

    /// <summary>
    /// Signs the designer in with other permissions.
    /// </summary>
    public void SignInWith(Permission[] permissions, string userId = UserId)
    {
        var identity = new ClaimsIdentity(
            permissions.Select(permission => new Claim(Permission.ClaimType, permission.Name))
                .Append(new Claim(ClaimTypes.NameIdentifier, userId))
                .Append(new Claim(ClaimTypes.Name, userId)),
            "Test");

        _httpContextAccessor.HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) };

        var options = new ThemeProfileItemOptions();

        CrestApps.OrchardCore.ThemeDesigner.Startup.AddSources(options, Localizer<CrestApps.OrchardCore.ThemeDesigner.Startup>());

        var clock = new FixedClock();
        var access = new ThemeDesignAccess(_httpContextAccessor, new PermissionClaimsAuthorizationService(), Options.Create(options), Localizer<ThemeDesignAccess>());
        var overrides = new TemplateOverridesManager(Overrides, new InMemoryDocumentManager<AdminTemplateOverridesDocument>());
        var siteItems = new ThemeSiteItems(Templates, AdminTemplates, Resources, _resourceManager.Object, overrides);
        var validator = new SiteResourceValidator(Resources, Options.Create(new ResourceManagementOptions()), Localizer<SiteResourceValidator>());
        var checks = new ThemeDesignChecks(Liquid.Object, validator, _resourceManager.Object, Localizer<ThemeDesignChecks>());

        // The catalog runs its own rules, then the rules other modules add.
        _resourceManager.Setup(manager => manager.ValidateAsync(It.IsAny<SiteResource>(), It.IsAny<CancellationToken>()))
            .Returns<SiteResource, CancellationToken>(async (resource, _) =>
            {
                var details = new ValidationResultDetails();

                foreach (var error in await validator.ValidateAsync(resource))
                {
                    details.Fail(error);
                }

                if (AddedRule?.Invoke(resource) is { } added)
                {
                    details.Fail(new ValidationResult(added));
                }

                return details;
            });

        var siteResourceService = new SiteResourceService(Resources, [], _httpContextAccessor, NullLogger<SiteResourceService>.Instance);
        var explorer = new Mock<IThemeShapeExplorer>();

        explorer.Setup(service => service.GetActiveThemesAsync()).ReturnsAsync(new ActiveThemes { SiteThemeId = "SiteTheme", AdminThemeId = "AdminTheme" });

        var handler = new ThemeTemplateAndResourceHandler(siteItems, checks, siteResourceService, _orchardResources.Object, Localizer<ThemeTemplateAndResourceHandler>());

        Store = new ThemeProfileStore(Session, _published, _states, clock);

        var editor = new ThemeProfileEditor(access, Store, [handler], clock, Localizer<ThemeProfileEditor>());

        Profiles = new ThemeProfileManager(access, Store, clock, Localizer<ThemeProfileManager>());
        Items = new ThemeProfileItemManager(access, Store, editor, siteItems, checks, explorer.Object, _orchardResources.Object, Localizer<ThemeProfileItemManager>());
        Publisher = new ThemeProfilePublisher(access, Store, editor, [handler], TagCache.Object, Localizer<ThemeProfilePublisher>());
        Context = new ThemeProfileContext(_httpContextAccessor, Store, access, new ThemePublishedProfileMonitor(), TagCache.Object);
    }

    /// <summary>
    /// Gets what a page is rendered with, worked out for one request: sign in again for the next one.
    /// </summary>
    public ThemeProfileContext Context { get; private set; }

    /// <summary>
    /// Makes a front-end template live the way Orchard Core's own page does, past the Theme Designer.
    /// </summary>
    public async Task SetLiveTemplateAsync(string name, string content)
    {
        var document = await Templates.GetOrCreateMutableAsync(null);
        document.Templates[name] = new Template { Content = content };
        await Templates.UpdateAsync(document);
    }

    /// <summary>
    /// Makes a site resource live the way the Site Resources page does, past the Theme Designer.
    /// </summary>
    public Task SetLiveResourceAsync(SiteResource resource)
    {
        resource.ItemId ??= $"resource-{++_nextResourceId}";

        return StoreAsync(resource);
    }

    public string GetLiveTemplate(string name)
        => Templates.Stored?.Templates.TryGetValue(name, out var template) == true ? template.Content : null;

    public SiteResource GetLiveResource(string name)
        => Resources.Stored?.Records.Values.FirstOrDefault(resource => string.Equals(resource.Name, name, StringComparison.OrdinalIgnoreCase));

    public async Task<string> CreateProfileAsync(string name)
    {
        var result = await Profiles.CreateAsync(name, null);

        Assert.Empty(result.Errors);
        await CommitAsync();

        return result.Id;
    }

    public Task<ThemeDesignResult> SaveTemplateAsync(string name, string content, string profileId = null)
        => SaveAsync(new ThemeProfileItem { Kind = ThemeProfileItemKinds.SiteTemplate, Name = name, Content = content }, profileId);

    public Task<ThemeDesignResult> SaveStylesheetAsync(string name, string content = "body { color: red; }", params string[] dependencies)
        => SaveResourceAsync(new SiteResource { Name = name, Content = content, Dependencies = [.. dependencies] });

    public Task<ThemeDesignResult> SaveResourceAsync(SiteResource resource, string profileId = null)
        => SaveAsync(new ThemeProfileItem { Kind = ThemeProfileItemKinds.GetResourceKind(resource.Type), Name = resource.Name, Resource = resource }, profileId);

    /// <summary>
    /// Saves an item the way the editor does: over the profile's own by that name, if it has one.
    /// </summary>
    public async Task<ThemeDesignResult> SaveAsync(ThemeProfileItem item, string profileId = null)
    {
        profileId ??= ProfileId;
        item.ItemId ??= (await GetContentAsync(profileId)).Find(item.Kind, item.Name)?.ItemId;

        var result = await Items.SaveAsync(profileId, item);

        await CommitAsync();

        return result;
    }

    /// <summary>
    /// Publishes a profile the way the review page does: with the plan the designer saw.
    /// </summary>
    public async Task<ThemeDesignResult> PublishAsync(string profileId = null)
    {
        var plan = await Publisher.GetPlanAsync(profileId ?? ProfileId);
        var result = await Publisher.PublishAsync(profileId ?? ProfileId, plan.Token);

        await CommitAsync();

        return result;
    }

    public async Task<ThemeProfileContent> GetContentAsync(string profileId = null)
        => new((await Store.FindAsync(profileId ?? ProfileId)).Items);

    public async Task<ThemeProfileItem> FindTemplateAsync(string name, string profileId = null)
        => (await GetContentAsync(profileId)).FindTemplate(ThemeDesignScope.Site, name)?.Clone();

    /// <summary>
    /// Gets what visitors get for a front-end template: the published profile's, or null.
    /// </summary>
    public async Task<string> GetPublishedTemplateAsync(string name)
        => (await Store.GetPublishedAsync()).Content.FindTemplate(ThemeDesignScope.Site, name)?.Content;

    public Task CommitAsync()
        => Session.SaveChangesAsync(TestContext.Current.CancellationToken);

    public async ValueTask DisposeAsync()
    {
        await Session.DisposeAsync();
        TemporarySqliteDatabase.DisposeAndDelete(_store, _databasePath);
    }

    private async Task StoreAsync(SiteResource resource)
    {
        var document = await Resources.GetOrCreateMutableAsync(null);
        document.Records[resource.ItemId] = resource;
        await Resources.UpdateAsync(document);
    }

    private static FormattingLocalizer<T> Localizer<T>() => new();

    // ASP.NET Core's own accessor keeps the context in an async local, which is lost when an async set-up method returns.
    private sealed class SignedInHttpContextAccessor : IHttpContextAccessor
    {
        public HttpContext HttpContext { get; set; }
    }

    private sealed class FormattingLocalizer<T> : IStringLocalizer<T>
    {
        public LocalizedString this[string name] => new(name, name);

        public LocalizedString this[string name, params object[] arguments] => new(name, string.Format(name, arguments));

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }
}
