using System.Security.Claims;
using CrestApps.OrchardCore.Dispatch.Core.Indexes;
using CrestApps.OrchardCore.Dispatch.Core.Services;
using CrestApps.OrchardCore.Dispatch.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.ResourcePlanning;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.ResourcePlanning.Services;
using Microsoft.AspNetCore.Authorization;
using CrestApps.OrchardCore.Dispatch.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Dispatch.ResourcePlanning;

/// <summary>
/// Field visits as resource planning's demand (plan M12 J): a scheduled visit takes its job and travel time from each
/// worker on it. Dispatch keeps its own minute-level assignment; resource planning only counts the time. The viewer sees
/// the visits with <see cref="DispatchPermissions.ViewDispatch"/>; without it they are busy time.
/// </summary>
internal sealed class ServiceVisitWorkItemSource : IWorkItemSource
{
    /// <summary>
    /// The kind of work of visits.
    /// </summary>
    public const string WorkItemKind = "ServiceVisit";

    private readonly ISession _session;
    private readonly ServiceVisitStore _visits;
    private readonly IAuthorizationService _authorizationService;

    internal readonly IStringLocalizer S;

    public ServiceVisitWorkItemSource(ISession session, ServiceVisitStore visits, IAuthorizationService authorizationService, IStringLocalizer<ServiceVisitWorkItemSource> stringLocalizer)
    {
        _session = session;
        _visits = visits;
        _authorizationService = authorizationService;
        S = stringLocalizer;
    }

    public string Kind => WorkItemKind;

    public LocalizedString DisplayName => S["Field visits"];

    public async Task<IReadOnlyList<WorkItemSummary>> ListAsync(WorkItemQuery query, ClaimsPrincipal viewer, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var workerIds = query.People.Select(person => person.StaffMemberId).Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToArray();

        // Visits are given to workers, never to a work role, and belong to no project.
        if (workerIds.Length == 0 || !query.Parent.IsEmpty || !string.IsNullOrEmpty(query.AccountId))
        {
            return [];
        }

        var from = query.FromUtc;
        var to = query.ToUtc;
        var visitIds = (await _session.QueryIndex<VisitWorkerIndex>(index =>
                index.WorkerId.IsIn(workerIds) && index.IsActive && index.StartUtc < to && index.EndUtc > from,
                collection: DispatchConstants.CollectionName)
            .OrderBy(index => index.StartUtc)
            .ThenBy(index => index.Id)
            .Take(ResourcePlanningConstants.MaxWorkItems)
            .ListAsync(cancellationToken))
            .Select(row => row.VisitId)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var summaries = await SummariesAsync(visitIds, viewer, cancellationToken);

        return query.IncludeClosed ? summaries : [.. summaries.Where(item => item.Status is WorkItemStatus.Planned or WorkItemStatus.InProgress)];
    }

    public Task<IReadOnlyList<WorkItemSummary>> GetAsync(IReadOnlyCollection<string> ids, ClaimsPrincipal viewer, CancellationToken cancellationToken = default)
        => SummariesAsync([.. (ids ?? []).Take(ResourcePlanningConstants.MaxWorkItems)], viewer, cancellationToken);

    public async Task<IReadOnlyList<WorkItemSummary>> SearchAsync(string text, ClaimsPrincipal viewer, int take, CancellationToken cancellationToken = default)
    {
        if (!await CanViewAsync(viewer))
        {
            return [];
        }

        var rows = _session.QueryIndex<ServiceVisitIndex>(index => index.IsOpen && index.StartUtc != null, collection: DispatchConstants.CollectionName);

        if (!string.IsNullOrWhiteSpace(text))
        {
            var search = text.Trim();

            rows = rows.Where(index => index.Number.Contains(search) || index.WorkOrderNumber.Contains(search) || index.Summary.Contains(search));
        }

        var ids = (await rows.OrderBy(index => index.StartUtc).ThenBy(index => index.Id).Take(Math.Clamp(take, 1, 100)).ListAsync(cancellationToken))
            .Select(row => row.ItemId)
            .ToList();

        return await SummariesAsync(ids, viewer, cancellationToken);
    }

    private async Task<IReadOnlyList<WorkItemSummary>> SummariesAsync(List<string> ids, ClaimsPrincipal viewer, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        var canView = await CanViewAsync(viewer);
        var summaries = new List<WorkItemSummary>();

        foreach (var visit in await _visits.GetAsync(ids, cancellationToken))
        {
            if (visit.StartUtc is not { } start || visit.EndUtc is not { } end)
            {
                continue;
            }

            var summary = new WorkItemSummary
            {
                Item = new RecordRef(Kind, visit.ItemId),
                Number = visit.Number,
                Title = string.IsNullOrEmpty(visit.WorkOrderNumber) ? visit.Summary : $"{visit.WorkOrderNumber} {visit.Summary}".Trim(),
                Url = $"~/Admin/dispatch/visits/{visit.ItemId}",
                Assignees = [.. visit.WorkerIds.Distinct(StringComparer.Ordinal).Select(workerId => new WorkItemPerson(workerId, null))],
                StartUtc = start,
                EndUtc = end,
                EffortMinutes = Math.Max(0, visit.DurationMinutes + (visit.TravelMinutes ?? 0)),
                Status = StatusOf(visit.Status),
                CanView = canView,
            };

            summaries.Add(canView ? summary : summary.Mask());
        }

        return summaries;
    }

    private async Task<bool> CanViewAsync(ClaimsPrincipal viewer)
        => viewer is not null && await _authorizationService.AuthorizeAsync(viewer, DispatchPermissions.ViewDispatch);

    private static WorkItemStatus StatusOf(VisitStatus status)
        => status switch
        {
            VisitStatus.EnRoute or VisitStatus.OnSite or VisitStatus.Paused => WorkItemStatus.InProgress,
            VisitStatus.Completed or VisitStatus.Incomplete => WorkItemStatus.Done,
            VisitStatus.Canceled => WorkItemStatus.Cancelled,
            _ => WorkItemStatus.Planned,
        };
}

/// <summary>
/// Releases the allocations of a visit that no longer needs anyone's time (plan M12 D): completed, ended incomplete or
/// canceled.
/// </summary>
internal sealed class VisitAllocationReleaser : IVisitObserver
{
    // Resolved when used: the allocation service reaches services that call the observers of this record.
    private readonly IServiceProvider _services;

    internal readonly IStringLocalizer S;

    public VisitAllocationReleaser(IServiceProvider services, IStringLocalizer<VisitAllocationReleaser> stringLocalizer)
    {
        _services = services;
        S = stringLocalizer;
    }

    public async Task OnEventAsync(ServiceVisit visit, string eventName, IReadOnlyDictionary<string, object> detail, CancellationToken cancellationToken = default)
    {
        if (visit is not null && eventName == DispatchConstants.Events.StatusChanged && visit.Status is VisitStatus.Completed or VisitStatus.Incomplete or VisitStatus.Canceled)
        {
            await _services.GetRequiredService<IAllocationService>().ReleaseForWorkItemAsync(new RecordRef(ServiceVisitWorkItemSource.WorkItemKind, visit.ItemId), S["The visit is over or canceled."], cancellationToken);
        }
    }
}

/// <summary>
/// With Resource Planning on, scheduled visits are demand on the planning board.
/// </summary>
[RequireFeatures(ResourcePlanningConstants.Features.ResourcePlanning)]
public sealed class ResourcePlanningStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddWorkItemSource<ServiceVisitWorkItemSource>(ServiceVisitWorkItemSource.WorkItemKind);
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IVisitObserver, VisitAllocationReleaser>());
    }
}
