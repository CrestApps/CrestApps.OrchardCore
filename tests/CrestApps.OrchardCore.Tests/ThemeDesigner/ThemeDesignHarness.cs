using System.ComponentModel.DataAnnotations;
using System.Linq.Expressions;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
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
using CrestApps.OrchardCore.ThemeDesigner.Drivers;
using CrestApps.OrchardCore.ThemeDesigner.Indexes;
using CrestApps.OrchardCore.ThemeDesigner.Migrations;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using CrestApps.OrchardCore.ThemeDesigner.StarterDesigns;
using CrestApps.OrchardCore.ThemeDesigner.Storage;
using ISession = YesSql.ISession;
using LayersPermissions = OrchardCore.Layers.Permissions;
using LiquidPermissions = OrchardCore.Liquid.Permissions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Admin;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Builders;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Contents;
using OrchardCore.DisplayManagement.Manifest;
using OrchardCore.Entities;
using OrchardCore.Environment.Cache;
using OrchardCore.Environment.Extensions;
using OrchardCore.Extensions;
using OrchardCore.Json;
using OrchardCore.Layers.Models;
using OrchardCore.Layers.Services;
using OrchardCore.Liquid;
using OrchardCore.Localization;
using OrchardCore.Modules.Manifest;
using OrchardCore.ResourceManagement;
using OrchardCore.Rules;
using OrchardCore.Rules.Services;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;
using OrchardCore.Templates.Models;
using TemplateOverridesManager = OrchardCore.Templates.Services.TemplateOverridesManager;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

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
        LayersPermissions.ManageLayers,
        CommonPermissions.EditContent,
        CommonPermissions.PublishContent,
    ];

    /// <summary>
    /// The one type of widget the site has.
    /// </summary>
    public const string WidgetType = "Notice";

    /// <summary>
    /// The layer widgets are in, unless a test names another one. The site doesn't have it until it is added.
    /// </summary>
    public const string LayerName = "Every page";

    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"theme-designer-{Guid.NewGuid():N}.db");
    private readonly InMemoryDocumentManager<ThemePublishedProfileDocument> _published = new();
    private readonly Mock<INamedCatalogManager<SiteResource>> _resourceManager = new();
    private readonly Mock<IResourceManager> _orchardResources = new();
    private readonly SignedInHttpContextAccessor _httpContextAccessor = new();

    private IStore _store;
    private int _nextResourceId;
    private int _nextConditionId;
    private readonly IOptions<DocumentJsonSerializerOptions> _serializerOptions = CreateSerializerOptions();
    private readonly SiteSettings _site = new() { IsReadOnly = false };

    private ThemeDesignHarness()
    {
        SiteLayers = new InMemoryLayerService(_serializerOptions.Value.SerializerOptions);

        IEnumerable<string> noErrors = [];
        Liquid.Setup(liquid => liquid.Validate(It.IsAny<string>(), out noErrors)).Returns(true);

        // The resources the modules and the theme define.
        _orchardResources
            .Setup(manager => manager.FindResource(It.Is<RequireSettings>(settings => settings.Name == "bootstrap" || settings.Name == "bootstrap-rtl" || settings.Name == "font-awesome")))
            .Returns<RequireSettings>(settings => new ResourceDefinition(new ResourceManifest(), "stylesheet", settings.Name));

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

    public ThemePublishedProfileMonitor Monitor { get; } = new();

    public ThemeProfileStore Store { get; private set; }

    public ThemeProfileManager Profiles { get; private set; }

    public ThemeProfileItemManager Items { get; private set; }

    public ThemeProfilePublisher Publisher { get; private set; }

    public ThemeProfileImporter Importer { get; private set; }

    public ThemeLayers Layers { get; private set; }

    public ThemeWidgets Widgets { get; private set; }

    public ThemeZones Zones { get; private set; }

    /// <summary>
    /// Whether the feature that brings layers and widgets is on, from the next sign-in.
    /// </summary>
    public bool HasLayers { get; set; } = true;

    /// <summary>
    /// Orchard Core's layers.
    /// </summary>
    public InMemoryLayerService SiteLayers { get; }

    /// <summary>
    /// The widgets the site has of its own.
    /// </summary>
    public List<LayerMetadata> SiteWidgets => SiteLayers.Widgets;

    /// <summary>
    /// The site's content types, by name.
    /// </summary>
    public Dictionary<string, ContentTypeDefinition> ContentTypes { get; } = new()
    {
        [WidgetType] = new ContentTypeDefinitionBuilder().WithName(WidgetType).WithDisplayName("Notice").Stereotype("Widget").Build(),
    };

    /// <summary>
    /// The profile the tests change, unless they name another one.
    /// </summary>
    public string ProfileId { get; private set; }

    public static async Task<ThemeDesignHarness> CreateAsync()
    {
        var harness = new ThemeDesignHarness();

        harness._store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={harness._databasePath};Pooling=False"));
        harness._store.RegisterIndexes(
            [new ThemeProfileIndexProvider(), new ThemeProfileVersionIndexProvider(), new ThemeProfileItemVersionIndexProvider(), new ThemeDesignUserStateIndexProvider()],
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

        if (HasLayers)
        {
            LayersStartup.AddSources(options, Localizer<LayersStartup>());
        }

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

        explorer.Setup(service => service.GetActiveThemesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new ActiveThemes { SiteThemeId = "SiteTheme", AdminThemeId = "AdminTheme" });

        // What the active theme and the modules draw pages with.
        explorer.Setup(service => service.ListShapesAsync(It.IsAny<ThemeDesignScope>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => ((IReadOnlyList<ThemeShapeInfo>)
            [
                .. ThemeTemplates.Select(name => new ThemeShapeInfo { ShapeType = name, BindingSource = $"Areas/SiteTheme/Views/{name}.liquid" }),
                .. ModuleTemplates.Select(name => new ThemeShapeInfo { ShapeType = name, BindingSource = $"Areas/SomeModule/Views/{name}.cshtml" }),
            ], ThemeTemplates.Count + ModuleTemplates.Count));

        Store = new ThemeProfileStore(Session, _published, clock);

        var handler = new ThemeTemplateAndResourceHandler(Store, siteItems, checks, siteResourceService, _orchardResources.Object, Localizer<ThemeTemplateAndResourceHandler>());

        var definitions = new Mock<IContentDefinitionManager>();
        definitions.Setup(manager => manager.GetTypeDefinitionAsync(It.IsAny<string>())).Returns<string>(name => Task.FromResult(ContentTypes.GetValueOrDefault(name)));

        var conditionIds = new Mock<IConditionIdGenerator>();
        conditionIds.Setup(generator => generator.GenerateUniqueId(It.IsAny<Condition>())).Callback<Condition>(condition => condition.ConditionId = $"condition-{++_nextConditionId}");

        Widgets = new ThemeWidgets(definitions.Object, _serializerOptions, NullLogger<ThemeWidgets>.Instance);
        Layers = new ThemeLayers(SiteLayers, Widgets, Store, conditionIds.Object, _serializerOptions, NullLogger<ThemeLayers>.Instance, Localizer<ThemeLayers>());

        var siteService = new Mock<ISiteService>();

        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(_site);
        siteService.Setup(service => service.LoadSiteSettingsAsync()).ReturnsAsync(_site);
        Zones = new ThemeZones(explorer.Object, siteItems, Store, Widgets, siteService.Object, SiteLayers, Localizer<ThemeZones>());

        IThemeProfileItemHandler[] handlers = !HasLayers ? [handler] :
        [
            handler,
            new ThemeWidgetHandler(Widgets, Zones, Layers, new PermissionClaimsAuthorizationService(), _httpContextAccessor, NullLogger<ThemeWidgetHandler>.Instance, Localizer<ThemeWidgetHandler>()),
        ];

        var editor = new ThemeProfileEditor(access, Store, handlers, clock, Localizer<ThemeProfileEditor>());

        var services = new ServiceCollection();

        foreach (var itemHandler in handlers)
        {
            services.AddSingleton(itemHandler);
        }

        Profiles = new ThemeProfileManager(access, Store, clock, services.BuildServiceProvider(), Localizer<ThemeProfileManager>());
        Items = new ThemeProfileItemManager(access, Store, editor, siteItems, checks, explorer.Object, _orchardResources.Object, handlers, Localizer<ThemeProfileItemManager>());
        Publisher = new ThemeProfilePublisher(access, Store, editor, siteItems, handlers, TagCache.Object, Localizer<ThemeProfilePublisher>());
        Importer = new ThemeProfileImporter(Store, editor, Publisher, clock, Localizer<ThemeProfileImporter>());

        var extensions = new Mock<IExtensionManager>();
        extensions.Setup(manager => manager.GetExtension(It.IsAny<string>())).Returns<string>(id => CreateExtension(id, id == "SiteTheme" ? "Theme" : "Module"));

        StarterDesigns = new ThemeStarterDesignManager(
            [DesignProvider],
            HasContents ? [SectionSource.Object] : [],
            Pictures is null ? [] : [Pictures.Object],
            Profiles,
            explorer.Object,
            extensions.Object,
            siteItems,
            access,
            Store,
            editor,
            Localizer<ThemeStarterDesignManager>());
        Context = new ThemeProfileContext(_httpContextAccessor, Store, access, Monitor, TagCache.Object, Options.Create(new AdminOptions()));
    }

    public ThemeStarterDesignManager StarterDesigns { get; private set; }

    public IThemeStarterDesignProvider DesignProvider { get; set; } = ShippedDesigns.CreateProvider();

    /// <summary>
    /// The site's media library, or none.
    /// </summary>
    public Mock<IStarterDesignPictures> Pictures { get; set; }

    /// <summary>
    /// The content the sections of a home page can show.
    /// </summary>
    public Mock<IStarterDesignSectionSource> SectionSource { get; } = CreateSectionSource();

    /// <summary>
    /// Whether the site has the feature that brings content, from the next sign-in.
    /// </summary>
    public bool HasContents { get; set; } = true;

    public List<string> ThemeTemplates { get; } = ["Layout", "MenuItem__MainMenu", "Content_Summary__BlogPost", "Blog__ListPart", "Widget__Paragraph"];

    public List<string> ModuleTemplates { get; } = ["Content", "Content_Summary__Product", "ListPart"];

    private static Mock<IStarterDesignSectionSource> CreateSectionSource()
    {
        var source = new Mock<IStarterDesignSectionSource>();

        source.Setup(service => service.ListTypesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["Drink"] = "Drink", ["Gig"] = "Gig" });
        source.Setup(service => service.ChooseAsync(It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync(() => [new ThemeStarterDesignSection { ContentType = "Drink" }]);
        source.Setup(service => service.GetOrderAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(ThemeStarterDesignSectionOrder.ListOrder);
        source.Setup(service => service.ReadDatesAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(new StarterDesignDates("Starts", false, 3, 0, 1));

        return source;
    }

    private static IExtensionInfo CreateExtension(string id, string type)
    {
        var manifest = new Mock<IManifestInfo>();
        manifest.SetupGet(info => info.Type).Returns(type);
        manifest.SetupGet(info => info.ModuleInfo).Returns(type == "Theme" ? new ThemeAttribute() : new ModuleAttribute());
        var extension = new Mock<IExtensionInfo>();
        extension.SetupGet(info => info.Id).Returns(id);
        extension.SetupGet(info => info.Exists).Returns(true);
        extension.SetupGet(info => info.Manifest).Returns(manifest.Object);

        return extension.Object;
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
    /// Adds a layer whose widgets show on every page, or when other conditions are met.
    /// </summary>
    public async Task AddLayerAsync(string name = LayerName, params Condition[] conditions)
    {
        Assert.Empty((await Layers.AddAsync(name, null)).Errors);
        Assert.Empty((await Layers.ChangeAsync(name, layer =>
        {
            layer.LayerRule.Conditions.AddRange(conditions.DefaultIfEmpty(new PageCondition { Path = "*" }));

            return true;
        })).Errors);
    }

    /// <summary>
    /// Makes a widget as its editor does.
    /// </summary>
    public ThemeProfileItem CreateWidget(string name, string zone = "Footer", double position = 0, string contentType = WidgetType, string layer = LayerName)
    {
        var item = new ThemeProfileItem { Kind = ThemeProfileItemKinds.Widget, Name = name };

        Widgets.Write(item, new ThemeWidget
        {
            Layer = layer,
            Zone = zone,
            Position = position,
            ContentItem = new ContentItem { ContentItemId = $"content-{name}", ContentType = contentType, DisplayText = name },
        });

        return item;
    }

    /// <summary>
    /// Makes the driver of the widget editor.
    /// </summary>
    public ThemeWidgetItemDisplayDriver CreateWidgetDriver(IContentItemDisplayManager contentItemDisplayManager)
        => new(Widgets, Zones, Layers, Profiles, Mock.Of<IContentManager>(), new PermissionClaimsAuthorizationService(), _httpContextAccessor, contentItemDisplayManager, Localizer<ThemeWidgetItemDisplayDriver>());

    /// <summary>
    /// Signs everyone out, as when a recipe runs.
    /// </summary>
    public void SignOut()
        => _httpContextAccessor.HttpContext = null;

    /// <summary>
    /// Saves an item the way the editor does: over the profile's own by that name, if it has one.
    /// </summary>
    public async Task<ThemeDesignResult> SaveAsync(ThemeProfileItem item, string profileId = null)
    {
        profileId ??= ProfileId;

        // Two widgets can have the same name.
        if (item.Kind != ThemeProfileItemKinds.Widget)
        {
            item.ItemId ??= (await GetContentAsync(profileId)).Find(item.Kind, item.Name)?.ItemId;
        }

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

    public static FormattingLocalizer<T> Localizer<T>() => new();

    // The conditions the site knows, registered as the Rules module does its own.
    private static IOptions<DocumentJsonSerializerOptions> CreateSerializerOptions()
        => new ServiceCollection()
            .AddOptions()
            .AddJsonDerivedTypeInfo<GroupCondition, Condition>()
            .AddJsonDerivedTypeInfo<PageCondition, Condition>()
            .AddTransient<IConfigureOptions<DocumentJsonSerializerOptions>, DocumentJsonSerializerOptionsConfiguration>()
            .BuildServiceProvider()
            .GetRequiredService<IOptions<DocumentJsonSerializerOptions>>();

    /// <summary>
    /// A condition of a feature of the site.
    /// </summary>
    public sealed class PageCondition : Condition
    {
        public string Path { get; set; }
    }

    /// <summary>
    /// Conditions that must all be met.
    /// </summary>
    public sealed class GroupCondition : ConditionGroup;

    /// <summary>
    /// Keeps the layers as Orchard Core stores them, so a condition no feature knows loses its settings here too.
    /// </summary>
    public sealed class InMemoryLayerService(JsonSerializerOptions options) : ILayerService
    {
        public string Stored { get; set; } = "{}";

        public int Updates { get; private set; }

        public List<LayerMetadata> Widgets { get; } = [];

        public Task<LayersDocument> LoadLayersAsync()
            => Task.FromResult(JsonSerializer.Deserialize<LayersDocument>(Stored, options));

        public Task<LayersDocument> GetLayersAsync()
            => LoadLayersAsync();

        public Task<IEnumerable<ContentItem>> GetLayerWidgetsAsync(Expression<Func<ContentItemIndex, bool>> predicate)
            => throw new NotSupportedException();

        public Task<IEnumerable<LayerMetadata>> GetLayerWidgetsMetadataAsync(Expression<Func<ContentItemIndex, bool>> predicate)
            => Task.FromResult(Widgets.Where(widget => Matches(predicate.Compile(), widget.ContentItem)));

        // A widget without a content item is published and has no draft.
        private static bool Matches(Func<ContentItemIndex, bool> predicate, ContentItem version)
            => predicate(new ContentItemIndex { Latest = version?.Latest ?? true, Published = version?.Published ?? true });

        public Task UpdateAsync(LayersDocument layers)
        {
            Stored = JsonSerializer.Serialize(layers, options);
            Updates++;

            return Task.CompletedTask;
        }
    }

    // ASP.NET Core's own accessor keeps the context in an async local, which is lost when an async set-up method returns.
    private sealed class SignedInHttpContextAccessor : IHttpContextAccessor
    {
        public HttpContext HttpContext { get; set; }
    }

    public sealed class FormattingLocalizer<T> : IStringLocalizer<T>
    {
        public LocalizedString this[string name] => new(name, name);

        // Plural texts pass their forms and arguments in one argument, as Orchard Core's own localizer expects.
        public LocalizedString this[string name, params object[] arguments]
            => arguments is [PluralizationArgument plural]
                ? new(name, string.Format(plural.Forms[plural.Count == 1 ? 0 : 1], [plural.Count, .. plural.Arguments]))
                : new(name, string.Format(name, arguments));

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }
}
