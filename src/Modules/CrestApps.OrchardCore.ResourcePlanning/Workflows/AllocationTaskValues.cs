using System.Globalization;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.ResourcePlanning.Services;

namespace CrestApps.OrchardCore.ResourcePlanning.Workflows;

/// <summary>
/// Reads the values of the allocation tasks.
/// </summary>
internal static class AllocationTaskValues
{
    public static DateOnly? Date(string value)
        => DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    public static int? Minutes(string hours)
        => decimal.TryParse(hours, NumberStyles.Number, CultureInfo.InvariantCulture, out var value) && value > 0
            ? (int)Math.Round(value * 60, MidpointRounding.AwayFromZero)
            : null;

    public static AllocationRequest RequestOf(Allocation allocation)
        => new()
        {
            WorkItem = allocation.WorkItem,
            StaffMemberId = allocation.StaffMemberId,
            WorkRoleId = allocation.WorkRoleId,
            StartDate = allocation.StartDate,
            EndDate = allocation.EndDate,
            MinutesPerDay = allocation.MinutesPerDay,
            TotalMinutes = allocation.TotalMinutes,
            Kind = allocation.Kind,
            OverrideReason = allocation.OverrideReason,
            Notes = allocation.Notes,
        };
}
