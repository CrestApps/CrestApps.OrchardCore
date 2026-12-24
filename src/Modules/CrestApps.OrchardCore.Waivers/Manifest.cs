using CrestApps.OrchardCore;
using CrestApps.OrchardCore.Resources;
using CrestApps.OrchardCore.Signatures;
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

[assembly: Feature(
    Id = WaiversConstants.Features.SigningLinks,
    Name = "Waiver Signing Links",
    Description = "Sends a waiver to a person as a single-use link they sign without an account, on a phone or a computer, through Signatures. The signature counts like one made on the site, with its evidence kept on the waiver and a signed copy on the signature request.",
    Category = "Organization",
    Dependencies =
    [
        WaiversConstants.Features.Waivers,
        SignaturesConstants.Features.Signatures,
    ]
)]
