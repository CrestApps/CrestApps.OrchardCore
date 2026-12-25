using System.Security.Claims;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using OrchardCore.AuditTrail.Services;
using OrchardCore.AuditTrail.Services.Models;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Projects.AuditTrail;

/// <summary>
/// The Audit Trail events of Projects (PSA lane hardening-2, gap G6; plan 16.2 "audit status, budget, baseline and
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

/// <summary>
/// What the Audit Trail keeps of a project event.
/// </summary>
public sealed class ProjectAuditData
{
    /// <summary>Gets or sets the project's number.</summary>
    public string Number { get; set; }

    /// <summary>Gets or sets the project's name.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets the account the project is for.</summary>
    public string AccountId { get; set; }

    /// <summary>Gets or sets the status before the change, for a status change.</summary>
    public string From { get; set; }

    /// <summary>Gets or sets the status after the change.</summary>
    public string To { get; set; }

    /// <summary>Gets or sets the budget, in the project's currency: the sum of its budget lines.</summary>
    public decimal Budget { get; set; }

    /// <summary>Gets or sets what else the event names: the baseline or the change order.</summary>
    public string Detail { get; set; }
}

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

/// <summary>
/// Records project changes in the Audit Trail when it is on.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.AuditTrail)]
public sealed class AuditTrailStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddTransient<IConfigureOptions<AuditTrailOptions>, ProjectsAuditTrailEvents>();
        services.TryAddScoped<ProjectAuditTrailHandler>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<Project>, ProjectAuditTrailHandler>(serviceProvider => serviceProvider.GetRequiredService<ProjectAuditTrailHandler>()));
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IProjectObserver, ProjectAuditTrailHandler>(serviceProvider => serviceProvider.GetRequiredService<ProjectAuditTrailHandler>()));
    }
}
