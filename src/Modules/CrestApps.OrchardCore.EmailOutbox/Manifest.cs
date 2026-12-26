using CrestApps.OrchardCore;
using CrestApps.OrchardCore.Emails;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "E-mail Outbox",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version
)]

[assembly: Feature(
    Id = TemplatedEmailOutboxConstants.Feature,
    Name = "E-mail Outbox",
    Description = "Stores the e-mails a person waits for (a confirmation link, a requester notice), tries each one at once and tries again the ones the e-mail service didn't take. Tickets and Mailing Lists send through it.",
    Category = "Communication",
    EnabledByDependencyOnly = true,
    Dependencies =
    [
        OrchardCoreFeatureIds.Jobs,
    ]
)]
