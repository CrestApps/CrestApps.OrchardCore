using CrestApps.OrchardCore;
using CrestApps.OrchardCore.BusinessHours;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.PhoneNumbers.Core;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "Outbound Rules",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version
)]

[assembly: Feature(
    Id = OutboundRulesConstants.FeatureId,
    Name = "Outbound Rules",
    Description = "The one check every outbound call and text passes: may this number be contacted, for this purpose, by this path, now? It answers from the dated calling rules of the United States, each state and Canada, what the person agreed to or stopped, and your own stricter values, and keeps every answer with its evidence.",
    Category = "Communication",
    EnabledByDependencyOnly = true,
    Dependencies =
    [
        BusinessHoursConstants.Features.BusinessHours,
        ConsentConstants.Features.Grants,
        PhoneNumberVerificationsConstants.Features.PhoneNumbers,
    ]
)]
