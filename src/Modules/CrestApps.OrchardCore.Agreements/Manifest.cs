using CrestApps.OrchardCore;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Resources;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "Agreements",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version
)]

[assembly: Feature(
    Id = AgreementsConstants.Features.Agreements,
    Name = "Agreements",
    Description = "Agreements with accounts, such as support or maintenance contracts: their period, status and the hours they cover (a block of hours or an allowance each month, rounded as agreed). Other modules add their terms and report the time spent under an agreement, which shows the hours used and left.",
    Category = "Organization",
    Dependencies =
    [
        AccountsConstants.Feature,
        ResourcesConstants.Feature.Area,
    ]
)]

[assembly: Feature(
    Id = AgreementsConstants.Features.Billing,
    Name = "Agreements Billing",
    Description = "Bills agreements through Invoicing: one recurring invoice plan per agreement with recurring lines, with quantities read on the billing day, and the overage, due milestones and top-ups as billable items, each once.",
    Category = "Organization",
    Dependencies =
    [
        AgreementsConstants.Features.Agreements,
        CrestApps.OrchardCore.Invoicing.InvoicingConstants.Features.Recurring,
        CrestApps.OrchardCore.Invoicing.InvoicingConstants.Features.Billing,
    ]
)]