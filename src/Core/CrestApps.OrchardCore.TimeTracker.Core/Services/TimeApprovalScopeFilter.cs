using CrestApps.OrchardCore.TimeTracker.Core.Indexes;
using CrestApps.OrchardCore.TimeTracker.Models;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.TimeTracker.Core.Services;

/// <summary>
/// The scope filter of time approvals: turns a <see cref="TimeApprovalScope"/> into a condition on
/// <see cref="TimeApprovalIndex"/>, so the filter runs in the database.
/// </summary>
public static class TimeApprovalScopeFilter
{
    /// <summary>
    /// Narrows a query to a scope.
    /// </summary>
    /// <typeparam name="TDocument">The document read.</typeparam>
    /// <param name="query">The query.</param>
    /// <param name="scope">The scope; <see langword="null"/> covers nobody.</param>
    /// <returns>The query, or <see langword="null"/> when the scope covers nobody.</returns>
    public static IQuery<TDocument, TimeApprovalIndex> Apply<TDocument>(IQuery<TDocument, TimeApprovalIndex> query, TimeApprovalScope scope)
        where TDocument : class
    {
        ArgumentNullException.ThrowIfNull(query);

        if (scope is null)
        {
            return null;
        }

        if (scope.All)
        {
            return query;
        }

        var users = scope.UserIds?.Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToArray() ?? [];
        var staff = scope.StaffMemberIds?.Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToArray() ?? [];

        return (users.Length, staff.Length) switch
        {
            (0, 0) => null,
            (_, 0) => query.Where(index => index.UserId.IsIn(users)),
            (0, _) => query.Where(index => index.StaffMemberId.IsIn(staff)),
            _ => query.Where(index => index.UserId.IsIn(users) || index.StaffMemberId.IsIn(staff)),
        };
    }

    /// <summary>
    /// Narrows an index query to a scope.
    /// </summary>
    /// <param name="query">The query.</param>
    /// <param name="scope">The scope; <see langword="null"/> covers nobody.</param>
    /// <returns>The query, or <see langword="null"/> when the scope covers nobody.</returns>
    public static IQueryIndex<TimeApprovalIndex> Apply(IQueryIndex<TimeApprovalIndex> query, TimeApprovalScope scope)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (scope is null)
        {
            return null;
        }

        if (scope.All)
        {
            return query;
        }

        var users = scope.UserIds?.Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToArray() ?? [];
        var staff = scope.StaffMemberIds?.Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToArray() ?? [];

        return (users.Length, staff.Length) switch
        {
            (0, 0) => null,
            (_, 0) => query.Where(index => index.UserId.IsIn(users)),
            (0, _) => query.Where(index => index.StaffMemberId.IsIn(staff)),
            _ => query.Where(index => index.UserId.IsIn(users) || index.StaffMemberId.IsIn(staff)),
        };
    }
}
