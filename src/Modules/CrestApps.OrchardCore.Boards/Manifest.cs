using CrestApps.OrchardCore;
using CrestApps.OrchardCore.Boards;
using CrestApps.OrchardCore.Resources;
using CrestApps.OrchardCore.Teams;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "Boards",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version
)]

[assembly: Feature(
    Id = BoardsConstants.Features.Boards,
    Name = "Boards",
    Description = "Boards of cards in columns for the records other modules keep (such as tickets): columns made of statuses, a filter, work-in-progress limits, swimlanes, and boards kept for oneself or shared with a team or everybody. A card shows only to people who may see its record, and dragging it to another column moves the record through its module's own rules.",
    Category = "Organization",
    Dependencies =
    [
        TeamsConstants.Features.Teams,
        ResourcesConstants.Feature.Area,
        OrchardCoreFeatureIds.Users,
    ]
)]
