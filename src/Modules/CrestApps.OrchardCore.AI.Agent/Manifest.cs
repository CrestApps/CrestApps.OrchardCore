using CrestApps.OrchardCore;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.Recipes.Core;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Id = AIFeatureIds.Agent,
    Name = "Orchard Core AI Agent",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version,
    Description = "Use natural language to run tasks, manage content, interact with OrchardCore features, and do much more with integrated AI-powered tools.",
    Category = "Artificial Intelligence",
    Dependencies =
    [
        AIFeatureIds.Area,
        CrestAppsRecipesConstants.Feature.Area,
        OutboundRulesConstants.FeatureId,
    ]
)]
