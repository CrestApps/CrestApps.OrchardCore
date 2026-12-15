using CrestApps.OrchardCore;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Commerce;
using CrestApps.OrchardCore.DataConnectors;
using CrestApps.OrchardCore.Integrations.Rmm;
using CrestApps.OrchardCore.Resources;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Webhooks;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "RMM Integration",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version
)]

[assembly: Feature(
    Id = RmmConstants.Features.Rmm,
    Name = "RMM Integration",
    Description = "Connects remote monitoring and management (RMM) tools: their organizations map to accounts, their devices sync into Assets and count as an agreement quantity, and their alerts open one ticket each (solved when the alert clears, if the connection says so). What nobody mapped goes to a triage desk. Turn on a provider feature for the tool.",
    Category = "Integrations",
    Dependencies =
    [
        AccountsConstants.Feature,
        CommerceConstants.Features.Foundation,
        DataConnectorConstants.Features.Http,
        ResourcesConstants.Feature.Area,
        TicketsConstants.Features.Tickets,
        WebhooksConstants.Feature.ProviderInbox,

        // The webhook endpoint takes anonymous calls; its rate limit is registered only with Rate Limits on.
        OrchardCoreFeatureIds.RateLimits,
    ]
)]

[assembly: Feature(
    Id = RmmConstants.Features.NinjaOne,
    Name = "RMM Integration - NinjaOne",
    Description = "Reads organizations and devices from NinjaOne's public API (OAuth client credentials) and takes its condition webhooks as alerts.",
    Category = "Integrations",
    Dependencies =
    [
        RmmConstants.Features.Rmm,
    ]
)]
