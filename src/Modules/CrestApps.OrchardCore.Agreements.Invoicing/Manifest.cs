using CrestApps.OrchardCore;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Invoicing;
using CrestApps.OrchardCore.Invoicing;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "Agreement Billing",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version
)]

[assembly: Feature(
    Id = AgreementInvoicingConstants.Features.Area,
    Name = "Agreement Billing",
    Description = "Bills agreements through invoices: their recurring lines on recurring plans, the overage of closed periods, milestones and top-ups, each once. An agreement is collected by hand or charged automatically to its account's payment method, which needs Checkout.",
    Category = "Commerce",
    Dependencies =
    [
        AgreementsConstants.Features.Agreements,
        InvoicingConstants.Features.Area,
        InvoicingConstants.Features.Recurring,
        OrchardCoreFeatureIds.Jobs,
    ]
)]
