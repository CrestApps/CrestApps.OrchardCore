using CrestApps.OrchardCore;
using CrestApps.OrchardCore.AccountingSync;
using CrestApps.OrchardCore.DataConnectors;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "Accounting Sync - Xero",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version,
    Description = "Connects Accounting Sync to Xero.",
    Category = "Commerce"
)]

[assembly: Feature(
    Id = AccountingSyncConstants.Features.Xero,
    Name = "Accounting Sync - Xero",
    Description = "Sends issued invoices, credit notes (allocated to their invoices), customers, items and prepaid revenue manual journals to Xero once each, and brings the payments recorded there back to their invoices through signed webhooks.",
    Category = "Commerce",
    Dependencies =
    [
        AccountingSyncConstants.Features.AccountingSync,

        // The OAuth client is kept in an HTTP API Data Connection.
        DataConnectorConstants.Features.Http,
    ]
)]
