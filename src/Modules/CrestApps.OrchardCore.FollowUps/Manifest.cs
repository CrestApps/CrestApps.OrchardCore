using CrestApps.OrchardCore;
using CrestApps.OrchardCore.FollowUps;
using CrestApps.OrchardCore.Timeline;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "Follow-ups",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version
)]

[assembly: Feature(
    Id = FollowUpsConstants.Features.FollowUps,
    Name = "Follow-ups",
    Description = "Scheduled follow-ups for any module: kinds of follow-up modules register (a proposal follow-up, a payment setup reminder, a renewal notice), each with a schedule and a send window set under Settings > Follow-ups, steps sent once and only in the send window, pause, resume and cancel, a follow-ups list, a follow-up timeline any record's page can show, notices through Notifications, and the Follow-up Due workflow event with the Schedule and Cancel Follow-up tasks.",
    Category = "Workflows",
    Dependencies =
    [
        TimelineConstants.Features.Timeline,
        OrchardCoreFeatureIds.Jobs,
    ]
)]
