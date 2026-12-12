using CrestApps.OrchardCore;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Psa.Portal;
using CrestApps.OrchardCore.Tickets;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "PSA Portal",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version
)]

[assembly: Feature(
    Id = PsaPortalConstants.Feature,
    Name = "PSA Portal",
    Description = "One client portal at /portal built from registered sections: my requests, request a service, the help center and, for an account's portal administrators, the account's approvals and people. An account can share its requests with all its members, and portal administrators must sign in with a second factor.",
    Category = "PSA",
    Dependencies =
    [
        AccountsConstants.Feature,
        TicketsConstants.Features.Portal,

        // The portal's posts are limited through Orchard Core's Rate Limits.
        OrchardCoreFeatureIds.RateLimits,
    ]
)]