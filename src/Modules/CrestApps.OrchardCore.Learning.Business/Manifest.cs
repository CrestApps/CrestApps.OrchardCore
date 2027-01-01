using CrestApps.OrchardCore;
using CrestApps.OrchardCore.Learning.Business;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "Training Business",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version
)]

[assembly: Feature(
    Id = LearningBusinessConstants.Feature,
    Name = "Training Business",
    Description = "The training business solution. Its Training business setup recipe makes a new site that sells courses, teaches them and issues certificates. The features it turns on are ordinary features of the Learning and Commerce modules; this one adds nothing by itself.",
    Category = "Learning",
    EnabledByDependencyOnly = true
)]
