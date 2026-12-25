using System.Security.Claims;

namespace CrestApps.OrchardCore.ResourcePlanning.Services;

/// <summary>
/// Says whose plans a user may see and change (plan M12 I, recipe R12): everybody's with
/// <see cref="ResourcePlanningPermissions.ViewAllResourcePlans"/>; otherwise, with
/// <see cref="ResourcePlanningPermissions.ViewResourcePlans"/>, their own and the people they manage through Staff
/// (their reports and the members of the teams they manage). Bookings of a work role nobody fills yet are seen by
/// anyone who may see plans. Every list, page, data set and workflow task goes through it.
/// </summary>
public interface IResourcePlanningAccessService
{
    /// <summary>
    /// Gets the people whose plans a user may see.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The scope, or <see langword="null"/> when the user may see no plan.</returns>
    Task<ResourcePlanScope> GetScopeAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets whether a user may book and change the allocations of a person, or of a work role when
    /// <paramref name="staffMemberId"/> is <see langword="null"/>.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="staffMemberId">The person, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Whether they may.</returns>
    Task<bool> CanManageAsync(ClaimsPrincipal user, string staffMemberId, CancellationToken cancellationToken = default);
}

/// <summary>
/// The people whose plans a user may see.
/// </summary>
public sealed class ResourcePlanScope
{
    /// <summary>
    /// Gets or sets whether the user sees everybody.
    /// </summary>
    public bool All { get; set; }

    /// <summary>
    /// Gets or sets the staff members the user sees, when not everybody.
    /// </summary>
    public IReadOnlyCollection<string> StaffMemberIds { get; set; } = [];

    /// <summary>
    /// Gets whether the scope covers a person's plan; a booking of a work role (no person) is always covered.
    /// </summary>
    /// <param name="staffMemberId">The person, or <see langword="null"/>.</param>
    /// <returns>Whether it does.</returns>
    public bool Allows(string staffMemberId)
        => All || string.IsNullOrEmpty(staffMemberId) || StaffMemberIds.Contains(staffMemberId, StringComparer.Ordinal);
}
