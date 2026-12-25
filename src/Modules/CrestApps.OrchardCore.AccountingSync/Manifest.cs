using CrestApps.OrchardCore;
using CrestApps.OrchardCore.AccountingSync;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Webhooks;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "Accounting Sync",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version,
    Description = "Keeps an accounting package in step with billing: issued invoices and credit notes go out once, payments come back once, with mappings, a sync log and retries.",
    Category = "Commerce"
)]

[assembly: Feature(
    Id = AccountingSyncConstants.Features.AccountingSync,
    Name = "Accounting Sync",
    Description = "Exports each issued invoice and credit note to an accounting package once and records each payment made there on its invoice once, with customer, item and tax code mappings, a sync log with retries, and the release of prepaid revenue per period. Enable a package's feature to connect one.",
    Category = "Commerce",
    Dependencies =
    [
        InvoicingConstants.Features.Area,
        // The settings page and the webhook keep the package's credentials in Secrets.
        OrchardCoreFeatureIds.Secrets,

        // Payments come back through the provider webhook inbox, which stores each delivery before it is handled.
        WebhooksConstants.Feature.ProviderInbox,

        // The webhook endpoint takes anonymous calls; its rate limit is registered only with Rate Limits on.
        OrchardCoreFeatureIds.RateLimits,
    ]
)]
