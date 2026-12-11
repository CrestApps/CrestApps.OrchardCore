using System.Security.Claims;
using CrestApps.OrchardCore.Staff.Models;
using Microsoft.AspNetCore.Authorization;

namespace CrestApps.OrchardCore.Staff.Services;

/// <summary>
/// The rules of the Staff list and the organization chart, shared by their admin pages and the staff AI tools, so a
/// manager sees the same people in both and the chart is drawn the same way.
/// </summary>
public static class StaffDirectoryViews
{
    /// <summary>
    /// The most people the organization chart draws.
    /// </summary>
    public const int MaxChartPeople = 2000;

    /// <summary>
    /// Narrows a staff search to the people the Staff list shows a person: everyone with
    /// <see cref="StaffPermissions.ViewStaff"/>; otherwise the people they manage (the members of their teams, else
    /// their reports), as a manager whose scope comes from another module, such as a Workforce team manager, sees them.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="scopeService">The staff scope service.</param>
    /// <param name="user">The person.</param>
    /// <param name="query">The search to narrow.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="false"/> when the person may see nobody.</returns>
    public static async Task<bool> ApplyListScopeAsync(IAuthorizationService authorizationService, IStaffScopeService scopeService, ClaimsPrincipal user, StaffQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(authorizationService);
        ArgumentNullException.ThrowIfNull(scopeService);
        ArgumentNullException.ThrowIfNull(query);

        if (user is null)
        {
            return false;
        }

        if (await authorizationService.AuthorizeAsync(user, StaffPermissions.ViewStaff))
        {
            return true;
        }

        var scope = await scopeService.GetScopeAsync(user, cancellationToken);

        if (scope.IsEmpty)
        {
            return false;
        }

        if (!scope.All)
        {
            if (scope.TeamIds.Count > 0)
            {
                query.TeamIds = [.. scope.TeamIds];
            }
            else
            {
                query.Ids = [.. scope.StaffMemberIds];
            }
        }

        return true;
    }

    /// <summary>
    /// Builds the organization chart: the people of a team (and its sub-teams), or everyone, who work on a day, each
    /// under their manager. A manager outside the chart (another team, or no longer working) puts the person at the top.
    /// </summary>
    /// <param name="manager">The staff manager.</param>
    /// <param name="teamId">The team, or <see langword="null"/> for everyone.</param>
    /// <param name="today">The day people must work on.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The people, by name, with their manager in the chart, and whether more than <see cref="MaxChartPeople"/> matched.</returns>
    public static async Task<StaffOrgChart> BuildOrgChartAsync(IStaffMemberManager manager, string teamId, DateOnly today, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(manager);

        var (count, people) = await manager.SearchAsync(new StaffQuery { TeamId = string.IsNullOrEmpty(teamId) ? null : teamId }, 0, MaxChartPeople, cancellationToken);
        var working = people.Where(person => person.IsEmployedOn(today)).ToList();
        var shown = working.Select(person => person.ItemId).ToHashSet(StringComparer.Ordinal);

        return new StaffOrgChart(
            [.. working
                .OrderBy(person => person.DisplayName, StringComparer.CurrentCultureIgnoreCase)
                .Select(person => new StaffOrgChartEntry(
                    person,
                    !string.IsNullOrEmpty(person.ManagerId) && shown.Contains(person.ManagerId) ? person.ManagerId : null))],
            count > MaxChartPeople);
    }
}

/// <summary>
/// An organization chart: the people, each with their manager in the chart.
/// </summary>
/// <param name="Entries">The people, by name.</param>
/// <param name="Truncated">Whether more people matched than the chart draws.</param>
public sealed record StaffOrgChart(IReadOnlyList<StaffOrgChartEntry> Entries, bool Truncated);

/// <summary>
/// A person on the organization chart.
/// </summary>
/// <param name="Person">The staff member.</param>
/// <param name="ParentId">Their manager in the chart, or <see langword="null"/> at the top.</param>
public sealed record StaffOrgChartEntry(StaffMember Person, string ParentId);
