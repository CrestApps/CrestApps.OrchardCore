using System.Security.Claims;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using Microsoft.AspNetCore.Http;
using OrchardCore.AuditTrail.Services;
using OrchardCore.AuditTrail.Services.Models;

namespace CrestApps.OrchardCore.Projects.AuditTrail;

/// <summary>
/// Writes project changes to the Audit Trail.
/// </summary>
internal sealed class ProjectAuditTrailHandler : CatalogEntryHandlerBase<Project>, IProjectObserver
{
    private readonly IAuditTrailManager _auditTrailManager;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public ProjectAuditTrailHandler(IAuditTrailManager auditTrailManager, IHttpContextAccessor httpContextAccessor)
    {
        _auditTrailManager = auditTrailManager;
        _httpContextAccessor = httpContextAccessor;
    }

    public override Task CreatedAsync(CreatedContext<Project> context, CancellationToken cancellationToken = default)
        => RecordAsync(ProjectsAuditTrailEvents.Created, context.Model);

    public override Task UpdatedAsync(UpdatedContext<Project> context, CancellationToken cancellationToken = default)
        => RecordAsync(ProjectsAuditTrailEvents.Updated, context.Model);

    public override Task DeletedAsync(DeletedContext<Project> context, CancellationToken cancellationToken = default)
        => RecordAsync(ProjectsAuditTrailEvents.Deleted, context.Model);

    public Task OnStatusChangedAsync(Project project, ProjectStatus previous, CancellationToken cancellationToken = default)
        => RecordAsync(ProjectsAuditTrailEvents.StatusChanged, project, previous.ToString());

    public Task OnBaselineCapturedAsync(Project project, ProjectBaseline baseline, CancellationToken cancellationToken = default)
        => RecordAsync(ProjectsAuditTrailEvents.BaselineCaptured, project, detail: baseline?.Name ?? baseline?.Id);

    public Task OnChangeOrderChangedAsync(Project project, ChangeOrder changeOrder, CancellationToken cancellationToken = default)
        => RecordAsync(ProjectsAuditTrailEvents.ChangeOrderChanged, project, detail: changeOrder is null ? null : $"{changeOrder.Number ?? changeOrder.ItemId}: {changeOrder.Status} ({changeOrder.AmountDelta})");

    private Task RecordAsync(string name, Project project, string from = null, string detail = null)
    {
        var user = _httpContextAccessor.HttpContext?.User;

        return _auditTrailManager.RecordEventAsync(new AuditTrailContext<ProjectAuditData>(
            name,
            ProjectsAuditTrailEvents.CategoryName,
            project.ItemId,
            userId: user?.FindFirstValue(ClaimTypes.NameIdentifier),
            userName: user?.Identity?.Name,
            new ProjectAuditData
            {
                Number = project.Number,
                Name = project.Name,
                AccountId = project.AccountId,
                From = from,
                To = project.Status.ToString(),
                Budget = project.BudgetLines?.Sum(line => line.Amount) ?? 0m,
                Detail = detail,
            }));
    }
}
