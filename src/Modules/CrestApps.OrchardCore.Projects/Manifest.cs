using CrestApps.OrchardCore;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Invoicing;
using CrestApps.OrchardCore.BusinessHours;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Projects;
using CrestApps.OrchardCore.Rates;
using CrestApps.OrchardCore.Resources;
using CrestApps.OrchardCore.Timeline;
using CrestApps.OrchardCore.Users;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "Projects",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version
)]

[assembly: Feature(
    Id = ProjectsConstants.Features.Projects,
    Name = "Projects",
    Description = "Fixed-scope work for customers: projects with phases, tasks, dependencies and milestones, a critical path schedule on a Business Hours calendar with a Gantt chart, budgets with actuals, baselines and change orders, under a Projects menu of their own.",
    Category = "Projects",
    Dependencies =
    [
        AccountsConstants.Feature,
        BusinessHoursConstants.Features.BusinessHours,
        RatesConstants.Features.Rates,
        ResourcesConstants.Feature.Area,

        // The people pickers of the project editor.
        UsersConstants.Feature.Area,

        // A project's notes, history and documents are its timeline.
        TimelineConstants.Features.Timeline,
    ]
)]

[assembly: Feature(
    Id = ProjectsConstants.Features.Templates,
    Name = "Project Templates",
    Description = "Project templates made of phases, tasks with the work roles they need, dependencies and a budget; new projects made from them, and accepted estimates turned into projects.",
    Category = "Projects",
    Dependencies =
    [
        ProjectsConstants.Features.Projects,
    ]
)]

[assembly: Feature(
    Id = ProjectsConstants.Features.Billing,
    Name = "Project Billing",
    Description = "Bills a fixed-price project's milestones through its agreement once they are achieved, and keeps a project whose billed milestones are not invoiced yet from closing without a reason.",
    Category = "Projects",
    Dependencies =
    [
        ProjectsConstants.Features.Projects,
        AgreementInvoicingConstants.Features.Area,

        // Work on a project is invoiced as billable items, grouped by project.
        InvoicingConstants.Features.Billing,
    ]
)]

[assembly: Feature(
    Id = ProjectsConstants.Features.Api,
    Name = "Projects API",
    Description = "Lets other systems list, read, create and change projects and their tasks, move tasks through their statuses and read the time on them over a JSON API, api/projects/v1, with the caller's project permissions and scope. Enable OpenAPI to document it.",
    Category = "Projects",
    Dependencies =
    [
        ProjectsConstants.Features.Projects,
    ]
)]

[assembly: Feature(
    Id = ProjectsConstants.Features.Portal,
    Name = "Project Portal",
    Description = "The projects of a customer's accounts on the front end: status, dates and milestones, and the change orders the account's administrators approve or reject.",
    Category = "Projects",
    Dependencies =
    [
        ProjectsConstants.Features.Projects,

        // Change order decisions are limited per user through Orchard Core's Rate Limits.
        OrchardCoreFeatureIds.RateLimits,
    ]
)]
