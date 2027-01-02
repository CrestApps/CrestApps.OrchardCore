using Microsoft.Extensions.Options;
using OrchardCore.AuditTrail.Services.Models;

namespace CrestApps.OrchardCore.Projects.AuditTrail;

/// <summary>
/// The Audit Trail events of Projects (plan 16.2 "audit status, budget, baseline and
/// change-order events"): a project added, changed (its budget included) or removed, its status changes and closing, a
/// baseline captured, and a change order's changes.
/// </summary>
internal sealed class ProjectsAuditTrailEvents : IConfigureOptions<AuditTrailOptions>
{
    public const string CategoryName = "Projects";
    public const string Created = "ProjectCreated";
    public const string Updated = "ProjectUpdated";
    public const string Deleted = "ProjectDeleted";
    public const string StatusChanged = "ProjectStatusChanged";
    public const string BaselineCaptured = "ProjectBaselineCaptured";
    public const string ChangeOrderChanged = "ProjectChangeOrderChanged";

    public void Configure(AuditTrailOptions options)
    {
        options.For<ProjectsAuditTrailEvents>(CategoryName, S => S["Projects"])
            .WithEvent(Created, S => S["Project added"], S => S["Someone added a project."], enableByDefault: true)
            .WithEvent(Updated, S => S["Project changed"], S => S["Someone changed a project, its team or its budget."], enableByDefault: true)
            .WithEvent(Deleted, S => S["Project removed"], S => S["Someone removed a project."], enableByDefault: true)
            .WithEvent(StatusChanged, S => S["Project status changed"], S => S["A project was started, put on hold, closed or canceled."], enableByDefault: true)
            .WithEvent(BaselineCaptured, S => S["Project baseline captured"], S => S["Someone captured a baseline of a project's plan."], enableByDefault: true)
            .WithEvent(ChangeOrderChanged, S => S["Change order changed"], S => S["A change order of a project was drafted, submitted, approved, rejected or applied."], enableByDefault: true);
    }
}
