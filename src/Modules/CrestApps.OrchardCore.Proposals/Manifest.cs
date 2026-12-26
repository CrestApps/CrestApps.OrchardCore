using CrestApps.OrchardCore;
using CrestApps.OrchardCore.Agreements.Invoicing;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Proposals;
using CrestApps.OrchardCore.Signatures;
using CrestApps.OrchardCore.Waivers;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "Proposals",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version
)]

[assembly: Feature(
    Id = ProposalsConstants.Features.Area,
    Name = "Proposals",
    Description = "Lets a client sign an estimate online, together with the master agreement when it isn't signed yet. A signed proposal becomes an active agreement and its first invoice. Agreements can also renew by a proposal.",
    Category = "Commerce",
    Dependencies =
    [
        AgreementInvoicingConstants.Features.Area,
        InvoicingConstants.Features.Estimates,
        SignaturesConstants.Features.Signatures,
        WaiversConstants.Features.SigningLinks,
        OrchardCoreFeatureIds.Jobs,
    ]
)]
