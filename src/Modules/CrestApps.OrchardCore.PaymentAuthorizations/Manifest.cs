using CrestApps.OrchardCore;
using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.PaymentAuthorizations;
using CrestApps.OrchardCore.Resources;
using CrestApps.OrchardCore.Signatures;
using CrestApps.OrchardCore.Users;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "Payment Authorizations",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version
)]

[assembly: Feature(
    Id = PaymentAuthorizationsConstants.Features.PaymentAuthorizations,
    Name = "Payment Authorizations",
    Description = "A payer's signed permission to charge a saved bank account or card: what it covers, the most one payment may take, how often and until when. Keeps the exact text signed with its evidence, lets payers see and revoke their authorizations, answers modules whether a charge is allowed, and deletes old ones when their time to be kept is over. It charges nothing itself.",
    Category = "Organization",
    Dependencies =
    [
        ResourcesConstants.Feature.Area,
        SignaturesConstants.Features.Signatures,
        TemplatedEmailOutboxConstants.Feature,

        // The outbox keeps nothing while this is off, and a signer without an account would never get their copy.
        OrchardCoreFeatureIds.Email,
        UsersConstants.Feature.Area,
        OrchardCoreFeatureIds.Jobs,
    ]
)]
