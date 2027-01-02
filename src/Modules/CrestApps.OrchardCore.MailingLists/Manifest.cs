using CrestApps.OrchardCore;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.MailingLists;
using CrestApps.OrchardCore.Resources;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "Mailing Lists",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version
)]

[assembly: Feature(
    Id = MailingListsConstants.Features.MailingLists,
    Name = "Mailing Lists",
    Description = "Mailing lists people sign up to, with double opt-in by e-mail, the evidence of each person's consent, unsubscribe links on the e-mail preferences page, and a provider seam that keeps a list at an outside e-mail marketing service.",
    Category = "Communication",
    Dependencies =
    [
        ConsentConstants.Features.Consent,
        ResourcesConstants.Feature.Area,
        OrchardCoreFeatureIds.Email,

        // The confirmation and welcome e-mails go through the durable outbox; only the E-mail Outbox feature
        // registers it.
        TemplatedEmailOutboxConstants.Feature,
        OrchardCoreFeatureIds.Jobs,
    ]
)]

[assembly: Feature(
    Id = MailingListsConstants.Features.SignupWidget,
    Name = "Mailing List Sign-up Widget",
    Description = "A newsletter sign-up widget that adds visitors to one or more mailing lists, protected by a trap field, the site's challenge and a rate limit.",
    Category = "Communication",
    Dependencies =
    [
        MailingListsConstants.Features.MailingLists,
        OrchardCoreFeatureIds.Widgets,
        OrchardCoreFeatureIds.RateLimits,
    ]
)]
