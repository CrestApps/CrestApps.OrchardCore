using Microsoft.Extensions.Options;
using OrchardCore.AuditTrail.Services.Models;

namespace CrestApps.OrchardCore.ResourcePlanning.AuditTrail;

/// <summary>
/// The Audit Trail events of Resource Planning: an allocation booked, changed (its hours,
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
