using CrestApps.OrchardCore;
using CrestApps.OrchardCore.AI.Suggestions;
using CrestApps.OrchardCore.Commerce;
using CrestApps.OrchardCore.Resources;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "AI Suggestions",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version
)]

[assembly: Feature(
    Id = AISuggestionsConstants.Feature.Area,
    Name = "AI Suggestions",
    Description = "Drafts and labels an AI model writes for one record as the signed-in user (a ticket triage, a summary, a draft reply, time entries, receipt fields, an article, a project plan), kept with the model, the prompt and the confidence until a person accepts or rejects them. Modules add the kinds; a triage applied on its own above its desk's threshold is recorded and can be undone.",
    Category = "Artificial Intelligence",
    Dependencies =
    [
        AIFeatureIds.Area,
        AIFeatureIds.Prompting,
        CommerceConstants.Features.Foundation,
        ResourcesConstants.Feature.Area,
    ]
)]
