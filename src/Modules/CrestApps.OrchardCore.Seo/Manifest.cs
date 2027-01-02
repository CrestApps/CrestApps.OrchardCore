using CrestApps.OrchardCore;
using CrestApps.OrchardCore.Seo;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "Advanced SEO",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version
)]

[assembly: Feature(
    Id = StructuredDataConstants.Feature.Area,
    Name = "Advanced SEO",
    Description = "Helps search engines and AI agents find, understand and quote the site. Publishes schema.org structured data (JSON-LD), scores every published page for SEO, AEO, GEO, AIO and LLMO with page audits and the Search Optimization part, serves llms.txt and Markdown versions of pages to AI agents, sets robots.txt rules for AI crawlers (with Orchard Core's SEO feature), and notifies search engines through IndexNow.",
    Category = "Content Management",
    Dependencies =
    [
        OrchardCoreFeatureIds.Contents,
        OrchardCoreFeatureIds.Liquid,
        OrchardCoreFeatureIds.Jobs,
    ]
)]
