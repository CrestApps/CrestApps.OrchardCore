using System.Security.Claims;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.ResourcePlanning.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using OrchardCore.AuditTrail.Services;
using OrchardCore.AuditTrail.Services.Models;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ResourcePlanning.AuditTrail;

/// <summary>
/// The Audit Trail events of Resource Planning (PSA lane hardening-2, gap G6): an allocation booked, changed (its hours,
/// dates, kind or an over-capacity override), released or removed.
/// </summary>
internal sealed class ResourcePlanningAuditTrailEvents : IConfigureOptions<AuditTrailOptions>
{
    public const string CategoryName = "ResourcePlanning";
    public const string Booked = "AllocationBooked";
    public const string Changed = "AllocationChanged";
    public const string Released = "AllocationReleased";
    public const string Deleted = "AllocationDeleted";

    public void Configure(AuditTrailOptions options)
    {
        options.For<ResourcePlanningAuditTrailEvents>(CategoryName, S => S["Resource planning"])
            .WithEvent(Booked, S => S["Allocation booked"], S => S["Someone booked a person's or a work role's hours."], enableByDefault: true)
            .WithEvent(Changed, S => S["Allocation changed"], S => S["Someone changed an allocation's hours, dates or kind, or overrode capacity."], enableByDefault: true)
            .WithEvent(Released, S => S["Allocation released"], S => S["An allocation was released."], enableByDefault: true)
            .WithEvent(Deleted, S => S["Allocation removed"], S => S["Someone removed an allocation."], enableByDefault: true);
    }
}

/// <summary>
/// What the Audit Trail keeps of an allocation event.
/// </summary>
public sealed class AllocationAuditData
{
    /// <summary>Gets or sets the work the hours are booked for.</summary>
    public string WorkItem { get; set; }

    /// <summary>Gets or sets the person booked, or <see langword="null"/> for a work role.</summary>
    public string StaffMemberId { get; set; }

    /// <summary>Gets or sets the work role booked.</summary>
    public string WorkRoleId { get; set; }

    /// <summary>Gets or sets the first day.</summary>
    public DateOnly StartDate { get; set; }

    /// <summary>Gets or sets the last day.</summary>
    public DateOnly EndDate { get; set; }

    /// <summary>Gets or sets the minutes a day, or the total minutes, booked.</summary>
    public string Minutes { get; set; }

    /// <summary>Gets or sets soft or hard.</summary>
    public string Kind { get; set; }

    /// <summary>Gets or sets the status after the change.</summary>
    public string Status { get; set; }

    /// <summary>Gets or sets what changed, the over-capacity reason, or the release's reason.</summary>
    public string Detail { get; set; }
}

/// <summary>
/// Writes allocation changes to the Audit Trail.
/// </summary>
internal sealed class AllocationAuditTrailHandler : CatalogEntryHandlerBase<Allocation>, IResourcePlanningObserver
{
    private readonly IAuditTrailManager _auditTrailManager;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public AllocationAuditTrailHandler(IAuditTrailManager auditTrailManager, IHttpContextAccessor httpContextAccessor)
    {
        _auditTrailManager = auditTrailManager;
        _httpContextAccessor = httpContextAccessor;
    }

    public override Task DeletedAsync(DeletedContext<Allocation> context, CancellationToken cancellationToken = default)
        => RecordAsync(ResourcePlanningAuditTrailEvents.Deleted, context.Model);

    public Task AllocationBookedAsync(Allocation allocation, CancellationToken cancellationToken = default)
        => RecordAsync(ResourcePlanningAuditTrailEvents.Booked, allocation, allocation.OverrideReason);

    public Task AllocationChangedAsync(Allocation allocation, Allocation previous, CancellationToken cancellationToken = default)
        => RecordAsync(ResourcePlanningAuditTrailEvents.Changed, allocation, Describe(allocation, previous));

    public Task AllocationReleasedAsync(Allocation allocation, CancellationToken cancellationToken = default)
        => RecordAsync(ResourcePlanningAuditTrailEvents.Released, allocation, allocation.ReleaseReason);

    // What changed, from what it was: the dates, the minutes, the kind and an override's reason.
    private static string Describe(Allocation allocation, Allocation previous)
    {
        if (previous is null)
        {
            return allocation.OverrideReason;
        }

        var changes = new List<string>();

        if (previous.StartDate != allocation.StartDate || previous.EndDate != allocation.EndDate)
        {
            changes.Add($"Dates {previous.StartDate:yyyy-MM-dd}..{previous.EndDate:yyyy-MM-dd} -> {allocation.StartDate:yyyy-MM-dd}..{allocation.EndDate:yyyy-MM-dd}");
        }

        if (previous.MinutesPerDay != allocation.MinutesPerDay || previous.TotalMinutes != allocation.TotalMinutes)
        {
            changes.Add($"Minutes {Minutes(previous)} -> {Minutes(allocation)}");
        }

        if (previous.Kind != allocation.Kind)
        {
            changes.Add($"Kind {previous.Kind} -> {allocation.Kind}");
        }

        if (previous.StaffMemberId != allocation.StaffMemberId)
        {
            changes.Add($"Person {previous.StaffMemberId} -> {allocation.StaffMemberId}");
        }

        if (!string.IsNullOrEmpty(allocation.OverrideReason) && allocation.OverrideReason != previous.OverrideReason)
        {
            changes.Add($"Override: {allocation.OverrideReason}");
        }

        return changes.Count == 0 ? null : string.Join("; ", changes);
    }

    private static string Minutes(Allocation allocation)
        => allocation.MinutesPerDay is { } perDay ? $"{perDay}/day" : allocation.TotalMinutes is { } total ? $"{total} total" : null;

    private Task RecordAsync(string name, Allocation allocation, string detail = null)
    {
        var user = _httpContextAccessor.HttpContext?.User;

        return _auditTrailManager.RecordEventAsync(new AuditTrailContext<AllocationAuditData>(
            name,
            ResourcePlanningAuditTrailEvents.CategoryName,
            allocation.ItemId,
            userId: user?.FindFirstValue(ClaimTypes.NameIdentifier),
            userName: user?.Identity?.Name,
            new AllocationAuditData
            {
                WorkItem = allocation.WorkItem.ToString(),
                StaffMemberId = allocation.StaffMemberId,
                WorkRoleId = allocation.WorkRoleId,
                StartDate = allocation.StartDate,
                EndDate = allocation.EndDate,
                Minutes = Minutes(allocation),
                Kind = allocation.Kind.ToString(),
                Status = allocation.Status.ToString(),
                Detail = detail,
            }));
    }
}

/// <summary>
/// Records allocation changes in the Audit Trail when it is on.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.AuditTrail)]
public sealed class AuditTrailStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddTransient<IConfigureOptions<AuditTrailOptions>, ResourcePlanningAuditTrailEvents>();
        services.TryAddScoped<AllocationAuditTrailHandler>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<Allocation>, AllocationAuditTrailHandler>(serviceProvider => serviceProvider.GetRequiredService<AllocationAuditTrailHandler>()));
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IResourcePlanningObserver, AllocationAuditTrailHandler>(serviceProvider => serviceProvider.GetRequiredService<AllocationAuditTrailHandler>()));
    }
}
