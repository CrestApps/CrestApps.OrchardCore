using System.ComponentModel.DataAnnotations;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Core.Handlers;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ResourcePlanning.Core.Services;

/// <summary>
/// Stamps allocations and checks the rules of their shape, for the service, recipes and imports alike (plan M12 E): a
/// person or a work role; minutes per day or total minutes, more than 0; an end not before the start, within
/// <see cref="ResourcePlanningConstants.MaxDays"/> days. The rules that need the person's capacity and the user's
/// permissions are the allocation service's.
/// </summary>
internal sealed class AllocationHandler : AuditedCatalogEntryHandlerBase<Allocation>
{
    internal readonly IStringLocalizer S;

    public AllocationHandler(IHttpContextAccessor httpContextAccessor, IClock clock, IStringLocalizer<AllocationHandler> stringLocalizer)
        : base(httpContextAccessor, clock)
    {
        S = stringLocalizer;
    }

    public override Task ValidatingAsync(ValidatingContext<Allocation> context, CancellationToken cancellationToken = default)
    {
        foreach (var error in AllocationRules.Check(context.Model, S))
        {
            context.Result.Fail(new ValidationResult(error.Message, [error.Member]));
        }

        return Task.CompletedTask;
    }
}

/// <summary>
/// The rules of an allocation's shape.
/// </summary>
internal static class AllocationRules
{
    public static IEnumerable<(string Member, string Message)> Check(Allocation allocation, IStringLocalizer S)
    {
        allocation.StaffMemberId = string.IsNullOrWhiteSpace(allocation.StaffMemberId) ? null : allocation.StaffMemberId.Trim();
        allocation.WorkRoleId = string.IsNullOrWhiteSpace(allocation.WorkRoleId) ? null : allocation.WorkRoleId.Trim();
        allocation.OverrideReason = string.IsNullOrWhiteSpace(allocation.OverrideReason) ? null : allocation.OverrideReason.Trim();

        if (allocation.StaffMemberId is null && allocation.WorkRoleId is null)
        {
            yield return (nameof(Allocation.StaffMemberId), S["Choose a person or a work role."]);
        }

        if (allocation.MinutesPerDay.HasValue == allocation.TotalMinutes.HasValue)
        {
            yield return (nameof(Allocation.MinutesPerDay), S["Book either hours a day or hours in all."]);
        }
        else if ((allocation.MinutesPerDay ?? allocation.TotalMinutes) <= 0)
        {
            yield return (nameof(Allocation.MinutesPerDay), S["Book more than 0 hours."]);
        }
        else if (allocation.MinutesPerDay > 24 * 60)
        {
            yield return (nameof(Allocation.MinutesPerDay), S["A day has at most 24 hours."]);
        }

        if (allocation.StartDate == default)
        {
            yield return (nameof(Allocation.StartDate), S["Choose the first day."]);
        }

        // The span is checked only once both days are set.
        if (allocation.EndDate == default)
        {
            yield return (nameof(Allocation.EndDate), S["Choose the last day."]);
        }
        else if (allocation.StartDate != default && allocation.EndDate < allocation.StartDate)
        {
            yield return (nameof(Allocation.EndDate), S["The last day can't be before the first."]);
        }
        else if (allocation.StartDate != default && allocation.EndDate.DayNumber - allocation.StartDate.DayNumber >= ResourcePlanningConstants.MaxDays)
        {
            yield return (nameof(Allocation.EndDate), S["An allocation covers at most {0} days.", ResourcePlanningConstants.MaxDays]);
        }
    }
}
