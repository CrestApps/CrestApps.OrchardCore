using CrestApps.OrchardCore;
using CrestApps.OrchardCore.KnowledgeBase;
using CrestApps.OrchardCore.Roles.Core;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "Knowledge Base",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version
)]

[assembly: Feature(
    Id = KnowledgeBaseConstants.Feature,
    Name = "Knowledge Base",
    Description = "Help articles for everyone, for signed-in people or for the roles you pick: a Knowledge Article content type with categories, drafts and versions, a help center at /help with search, \"was this helpful?\" feedback, and suggestions other modules show while people write a request or a reply.",
    Category = "Content Management",
    Dependencies =
    [
        OrchardCoreFeatureIds.Contents,
        OrchardCoreFeatureIds.Title,
        OrchardCoreFeatureIds.Autoroute,
        OrchardCoreFeatureIds.Markdown,

        // An article's category is a term of the Knowledge Base Categories taxonomy.
        OrchardCoreFeatureIds.Taxonomies,

        // Who may read an article is the restricted role picker of Content Access Control, and its index filters the
        // help center in SQL.
        ContentAccessControlConstants.Feature,

        // The anonymous "Was this helpful?" answers are limited through Orchard Core's Rate Limits.
        OrchardCoreFeatureIds.RateLimits,
    ]
)]

[assembly: Feature(
    Id = CrestApps.OrchardCore.KnowledgeBase.Lifecycle.KnowledgeLifecycleConstants.Feature,
    Name = "Knowledge Base Lifecycle",
    Description = "An owner, a review date (the owner is reminded when Follow-ups is on), and the states Draft, In review, Published and Retired for each article; publishing in a governed category asks Approvals; Create Article from a ticket, linked to it, and known errors of problem tickets.",
    Category = "Content Management",
    Dependencies =
    [
        KnowledgeBaseConstants.Feature,

        // The owner is chosen with the Users feature's user picker.
        CrestApps.OrchardCore.Users.UsersConstants.Feature.Area,
    ]
)]
