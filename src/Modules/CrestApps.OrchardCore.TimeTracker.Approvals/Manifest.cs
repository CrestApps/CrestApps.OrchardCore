using CrestApps.OrchardCore;
using CrestApps.OrchardCore.Approvals;
using CrestApps.OrchardCore.Rates;
using CrestApps.OrchardCore.Staff;
using CrestApps.OrchardCore.TimeTracker;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "Time Tracker Approvals",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version
)]

[assembly: Feature(
    Id = TimeTrackerConstants.Features.Approvals,
    Name = "Time Approval",
    Description = "Approve people's time per period before it is billed or paid: people submit their week (or their pay period) from My Week, their manager approves it in Approvals, submitted and approved time is locked and corrected by reversals, and approval rates each billable-stage entry and makes billable items for the minutes an agreement doesn't cover. With the Workforce Time Clock, approving a timesheet approves the same period.",
    Category = "Workforce",
    Dependencies =
    [
        TimeTrackerConstants.Features.TimeTracker,
        ApprovalsConstants.Features.Approvals,
        StaffConstants.Features.Staff,
        RatesConstants.Features.Rates,
    ]
)]
