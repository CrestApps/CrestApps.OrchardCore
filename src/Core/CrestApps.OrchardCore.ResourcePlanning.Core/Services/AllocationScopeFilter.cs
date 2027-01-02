using System.Linq.Expressions;
using CrestApps.OrchardCore.ResourcePlanning.Core.Indexes;
using CrestApps.OrchardCore.ResourcePlanning.Services;
using YesSql.Services;

namespace CrestApps.OrchardCore.ResourcePlanning.Core.Services;

/// <summary>
/// The allocations a user may see, as one rule the list, the board and the data set apply in SQL.
/// </summary>
public static class AllocationScopeFilter
{
    // A value no id ever has, so an empty list matches nothing in an IN clause.
    private static readonly string[] _none = ["\u0000"];

    /// <summary>
    /// Gets the scope as a condition on <see cref="AllocationIndex"/>: everything, or the people of the scope and the
    /// bookings of work roles.
    /// </summary>
    /// <param name="scope">The scope.</param>
    /// <returns>The condition.</returns>
    public static Expression<Func<AllocationIndex, bool>> ToPredicate(ResourcePlanScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);

        if (scope.All)
        {
            return index => true;
        }

        var ids = scope.StaffMemberIds is { Count: > 0 } ? scope.StaffMemberIds.ToArray() : _none;

        return index => index.StaffMemberId == null || index.StaffMemberId.IsIn(ids);
    }
}
