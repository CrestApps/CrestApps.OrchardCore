using CrestApps.Core.AI;
using CrestApps.Core.DataIngestion;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Core.Http;
using CrestApps.OrchardCore.Core.ModelBinding;
using CrestApps.OrchardCore.Seo.AI;
using CrestApps.OrchardCore.Seo.AICrawlers;
using CrestApps.OrchardCore.Seo.Audits;
using CrestApps.OrchardCore.Seo.Audits.Checks;
using CrestApps.OrchardCore.Seo.Drivers;
using CrestApps.OrchardCore.Seo.Endpoints;
using CrestApps.OrchardCore.Seo.Handlers;
using CrestApps.OrchardCore.Seo.Indexes;
using CrestApps.OrchardCore.Seo.IndexNow;
using CrestApps.OrchardCore.Seo.Liquid;
using CrestApps.OrchardCore.Seo.LlmsTxt;
using CrestApps.OrchardCore.Seo.Markdown;
using CrestApps.OrchardCore.Seo.Migrations;
using CrestApps.OrchardCore.Seo.Models;
using CrestApps.OrchardCore.Seo.Navigation;
using CrestApps.OrchardCore.Seo.Providers;
using CrestApps.OrchardCore.Seo.SchemaOrg;
using CrestApps.OrchardCore.Seo.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.Contents;
using OrchardCore.ContentTypes.Editors;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Implementation;
using OrchardCore.Liquid;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;
using OrchardCore.Seo;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Seo;

/// <summary>
/// Registers the structured data engine, the page's JSON-LD script, llms.txt and the Markdown pages, the page audit,
/// the site settings and the Schema.org and Search Optimization parts.
/// </summary>
public sealed class Startup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddInvariantNumberInputs();

        services
            .AddScoped<IStructuredDataManager, StructuredDataManager>()
            .AddScoped<IPageStructuredData, PageStructuredData>()
            .AddScoped<IStructuredDataProvider, ContentItemStructuredDataProvider>()
            .AddScoped<IStructuredDataProvider, SchemaOrgPartStructuredDataProvider>()
            .AddScoped<IStructuredDataProvider, SiteStructuredDataProvider>();

        services.AddScoped<IContentDisplayDriver, StructuredDataContentDriver>();
        services.AddScoped<IContentDisplayDriver, MarkdownAlternateContentDriver>();
        services.AddScoped<IShapeDisplayEvents, StructuredDataScriptShapeEvents>();
        services.AddLiquidFilter<StructuredDataFilter>("structured_data");
        services
            .AddScoped<ContentItemUrlResolver>()
            .AddScoped<SchemaOrgContentSources>()
            .AddScoped<SchemaOrgConfigurator>();

        services
            .AddContentPart<SchemaOrgPart>()
            .UseDisplayDriver<SchemaOrgPartDisplayDriver>();
        services.AddScoped<IContentTypePartDefinitionDisplayDriver, SchemaOrgPartSettingsDisplayDriver>();
        services.AddDataMigration<SchemaOrgPartMigrations>();

        services
            .AddContentPart<SearchOptimizationPart>()
            .UseDisplayDriver<SearchOptimizationPartDisplayDriver>();
        services.AddDataMigration<SearchOptimizationPartMigrations>();

        // The one rule of what is offered to search engines and AI agents, and the Markdown of pages.
        services.AddScoped<ISeoContentVisibility, SeoContentVisibility>();
        services.AddCoreHtmlToMarkdownConverter();
        services
            .AddScoped<IContentMarkdownRenderer, ContentMarkdownRenderer>()
            .AddScoped<IContentMarkdownProvider, MarkdownBodyMarkdownProvider>();

        // llms.txt and llms-full.txt.
        services
            .AddScoped<LlmsTxtService>()
            .AddScoped<ILlmsTxtSectionProvider, SiteSettingsLlmsTxtProvider>()
            .AddScoped<IContentHandler, LlmsTxtCacheContentHandler>()
            .AddSiteDisplayDriver<LlmsTxtSettingsDisplayDriver>();

        // The page audit: the checks, the scores and the admin pages under Content › SEO.
        services
            .AddScoped<SeoPageReader>()
            .AddScoped<SeoAuditService>()
            .AddScoped<IContentHandler, SeoAuditContentHandler>()
            .AddScoped<IContentDisplayDriver, SeoAuditContentDriver>()
            .AddJob<SeoAuditJob>(SeoAuditJob.Name, SeoAuditJob.Describe)
            .ReplaceBackgroundTask(SeoAuditJob.Name, "CrestApps.OrchardCore.Seo.Audits.SeoAuditBackgroundTask")
            .AddIndexProvider<SeoPageAuditIndexProvider>()
            .AddDisplayDriver<SeoPageAudit, SeoPageAuditDisplayDriver>()
            .AddSiteDisplayDriver<SeoAuditSettingsDisplayDriver>();
        services.AddDataMigration<SeoPageAuditMigrations>();
        services.AddHttpClient(SeoPageReader.HttpClientName, client =>
        {
            client.Timeout = TimeSpan.FromSeconds(30);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("CrestApps-SEO-Audit/1.0");
        })
            // SeoPageReader follows a redirect itself, and only to the site's own host. That host can be on the private
            // network, behind a proxy or on the developer's computer; cloud metadata services are refused even so.
            .ConfigurePrimaryHttpMessageHandler(provider => EgressNetwork.CreateHandler(allowLoopback: true, allowPrivateNetwork: true, allowRedirects: false, EgressNetwork.GetProxy(provider)));
        AddChecks(services);

        // IndexNow: changed pages are sent to the search engines that share it, or to the HTTPS address an administrator
        // entered, so the client is kept off the site's own network.
        services
            .AddScoped<IndexNowClient>()
            .AddScoped<IndexNowChangeTracker>()
            .AddScoped<IContentHandler, IndexNowContentHandler>()
            .AddSiteDisplayDriver<IndexNowSettingsDisplayDriver>();
        services.AddEgressGuardedHttpClient(
            IndexNowClient.HttpClientName,
            client =>
            {
                client.Timeout = TimeSpan.FromSeconds(60);
                client.DefaultRequestHeaders.UserAgent.ParseAdd("CrestApps-SEO-IndexNow/1.0");
            },
            configureResilience: null);

        services
            .AddPermissionProvider<AdvancedSeoPermissionsProvider>()
            .AddSiteDisplayDriver<StructuredDataSettingsDisplayDriver>()
            .AddNavigationProvider<AdvancedSeoAdminMenu>();
        services.AddSiteSettingsPermission(StructuredDataConstants.SettingsGroupId, AdvancedSeoPermissionsProvider.ManageAdvancedSeoSettings);
    }

    /// <inheritdoc/>
    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
    {
        routes.MapLlmsTxtEndpoints();
        app.UseMiddleware<IndexNowKeyMiddleware>();
    }

    private static void AddChecks(IServiceCollection services)
    {
        services
            .AddSeoCheck<HttpStatusCheck>()
            .AddSeoCheck<IndexableCheck>()
            .AddSeoCheck<CanonicalCheck>()
            .AddSeoCheck<CrawlableLinksCheck>()
            .AddSeoCheck<LinkTextCheck>()
            .AddSeoCheck<ImageAltCheck>()
            .AddSeoCheck<ViewportCheck>()
            .AddSeoCheck<HtmlLanguageCheck>()
            .AddSeoCheck<UrlSlugCheck>()
            .AddSeoCheck<HttpsCheck>()
            .AddSeoCheck<ServerRenderedTextCheck>()
            .AddSeoCheck<TitleCheck>()
            .AddSeoCheck<MetaDescriptionCheck>()
            .AddSeoCheck<HeadingStructureCheck>()
            .AddSeoCheck<KeyphrasePlacementCheck>()
            .AddSeoCheck<KeyphraseDensityCheck>()
            .AddSeoCheck<ContentLengthCheck>()
            .AddSeoCheck<SectionLengthCheck>()
            .AddSeoCheck<ReadabilityCheck>()
            .AddSeoCheck<InternalLinksCheck>()
            .AddSeoCheck<SocialCardsCheck>()
            .AddSeoCheck<StructuredDataValidCheck>()
            .AddSeoCheck<SchemaRequiredPropertiesCheck>()
            .AddSeoCheck<SchemaRecommendedPropertiesCheck>()
            .AddSeoCheck<PublisherCheck>()
            .AddSeoCheck<BreadcrumbCheck>()
            .AddSeoCheck<AuthorCheck>()
            .AddSeoCheck<StructuredDataMatchesCheck>()
            .AddSeoCheck<QuestionHeadingsCheck>()
            .AddSeoCheck<DirectAnswerCheck>()
            .AddSeoCheck<ListsAndTablesCheck>()
            .AddSeoCheck<CitesSourcesCheck>()
            .AddSeoCheck<StatisticsCheck>()
            .AddSeoCheck<QuotationsCheck>()
            .AddSeoCheck<SelfContainedSectionsCheck>()
            .AddSeoCheck<DateShownCheck>()
            .AddSeoCheck<AICrawlersAllowedCheck>()
            .AddSeoCheck<MarkdownVersionCheck>()
            .AddSeoCheck<LlmsTxtListedCheck>();
    }
}

/// <summary>
/// Serves the Markdown version of pages and writes their breadcrumbs, which need Autoroute to map paths to content
/// items.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Autoroute)]
public sealed class AutorouteStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IStructuredDataProvider, BreadcrumbStructuredDataProvider>();
    }

    /// <inheritdoc/>
    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
    {
        app.UseMiddleware<MarkdownPageMiddleware>();
    }
}

/// <summary>
/// Uses the SEO meta data editors set with Orchard Core's SEO module, and merges the JSON-LD they type there into
/// the page's single JSON-LD script, when that module is enabled.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Seo)]
public sealed class SeoStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddScoped<IStructuredDataProvider, SeoMetaStructuredDataProvider>()
            .AddScoped<IStructuredDataProvider, EditorJsonLdStructuredDataProvider>()
            .AddScoped<IContentHandler, SeoAspectJsonLdHandler>();

        // What robots.txt tells AI crawlers. AICrawlerRobotsStartup adds it to Orchard Core's robots.txt.
        services
            .AddTransient<IConfigureOptions<AICrawlerOptions>, AICrawlerCatalog>()
            .AddSiteDisplayDriver<AICrawlerSettingsDisplayDriver>();

        // The AI crawler cards are on Orchard Core's Robots page, so the Advanced SEO permission opens that page too.
        services.AddSiteSettingsPermission(SeoConstants.RobotsSettingsGroupId, AdvancedSeoPermissionsProvider.ManageAdvancedSeoSettings);
    }
}

/// <summary>
/// Adds the AI crawler rules to Orchard Core's <c>robots.txt</c>, after the rules of every other feature: robots
/// handlers run in the order of their registration, and allowed AI crawlers get a copy of the rules written so far for
/// all robots.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Seo)]
public sealed class AICrawlerRobotsStartup : StartupBase
{
    public override int Order => 10_000;

    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddTransient<IRobotsHandler, AICrawlerRobotsHandler>();
    }
}

/// <summary>
/// Tells search engines how to search the site when Orchard Core's Search feature is enabled.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Search)]
public sealed class SearchStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IStructuredDataProvider, SearchActionStructuredDataProvider>();
    }
}

/// <summary>
/// Offers AI tools that configure the site's structured data when AI is enabled, so an agent, such as the admin's AI
/// chat, can describe a content type with schema.org.
/// </summary>
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIStartup(IStringLocalizer<AIStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<GetSchemaOrgOptionsTool>(GetSchemaOrgOptionsTool.TheName)
            .WithTitle(S["Get Schema.org options"])
            .WithDescription(S["Lists the schema.org types and, for a content type, its structured data settings, its values and the suggested mappings."])
            .WithCategory(S["Search engine optimization"])
            .AsRead()
            .RequirePermission(ContentTypesPermissions.ViewContentTypes)
            .Selectable();

        services.AddCoreAITool<ConfigureContentTypeSchemaOrgTool>(ConfigureContentTypeSchemaOrgTool.TheName)
            .WithTitle(S["Configure content type Schema.org"])
            .WithDescription(S["Sets the schema.org type of a content type and maps its properties to the content type's fields."])
            .WithCategory(S["Search engine optimization"])
            .AsSecurity()
            .RequirePermission(ContentTypesPermissions.EditContentTypes)
            .Selectable();

        services.AddCoreAITool<ConfigureSiteStructuredDataTool>(ConfigureSiteStructuredDataTool.TheName)
            .WithTitle(S["Configure site structured data"])
            .WithDescription(S["Reads or changes the site's publisher, logo and profiles, and whether pages describe the web site."])
            .WithCategory(S["Search engine optimization"])
            .AsWrite()
            .RequirePermission(AdvancedSeoPermissionsProvider.ManageAdvancedSeoSettings)
            .Selectable();
    }
}
