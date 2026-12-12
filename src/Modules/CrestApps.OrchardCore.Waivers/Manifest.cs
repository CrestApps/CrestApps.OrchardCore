using CrestApps.OrchardCore;
using CrestApps.OrchardCore.Resources;
using CrestApps.OrchardCore.Waivers;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "Waivers",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version
)]

[assembly: Feature(
    Id = WaiversConstants.Features.Waivers,
    Name = "Waivers and Consent Forms",
    Description = "Waivers and consent forms people sign, such as a liability waiver, a media consent or a code of conduct: documents with versions, a re-sign interval, signing for oneself or for someone in one's care (a parent for a child), and a service other modules ask whether a person has signed what they need, to gate a registration or a check-in.",
    Category = "Organization",
    Dependencies =
    [
        ResourcesConstants.Feature.Area,
    ]
)]
