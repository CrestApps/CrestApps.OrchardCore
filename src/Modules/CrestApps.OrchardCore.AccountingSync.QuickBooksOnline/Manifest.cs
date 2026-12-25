using CrestApps.OrchardCore;
using CrestApps.OrchardCore.AccountingSync;
using CrestApps.OrchardCore.DataConnectors;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "Accounting Sync - QuickBooks Online",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version,
    Description = "Connects Accounting Sync to QuickBooks Online.",
    Category = "Commerce"
)]

[assembly: Feature(
    Id = AccountingSyncConstants.Features.QuickBooksOnline,
    Name = "Accounting Sync - QuickBooks Online",
    Description = "Sends issued invoices, credit memos, customers, items and prepaid revenue journals to QuickBooks Online once each, and brings the payments recorded there back to their invoices through signed webhooks.",
    Category = "Commerce",
    Dependencies =
    [
        AccountingSyncConstants.Features.AccountingSync,

        // The OAuth client is kept in an HTTP API Data Connection.
        DataConnectorConstants.Features.Http,
    ]
)]
