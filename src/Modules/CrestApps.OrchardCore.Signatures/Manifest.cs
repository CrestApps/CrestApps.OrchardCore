using CrestApps.OrchardCore;
using CrestApps.OrchardCore.Attachments;
using CrestApps.OrchardCore.BusinessDocuments;
using CrestApps.OrchardCore.Resources;
using CrestApps.OrchardCore.Signatures;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "Signatures",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version
)]

[assembly: Feature(
    Id = SignaturesConstants.Features.Signatures,
    Name = "Signatures",
    Description = "Signature requests on any record, sent as a single-use link that needs no account: a signing page for phones and computers (draw, type or click to accept), one evidence record (signer, time, document version and SHA-256, consent text, browser and network address), a certificate PDF kept as an encrypted attachment of the request, timeline entries and workflow events.",
    Category = "Organization",
    Dependencies =
    [
        ResourcesConstants.Feature.Area,
        AttachmentsConstants.Features.Attachments,
        BusinessDocumentsConstants.Features.Pdf,
        OrchardCoreFeatureIds.Jobs,
    ]
)]
