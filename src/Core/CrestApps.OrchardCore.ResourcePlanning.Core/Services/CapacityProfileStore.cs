using CrestApps.OrchardCore.ResourcePlanning.Core.Indexes;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.ResourcePlanning.Core.Services;

/// <summary>
/// Keeps capacity profiles in the Resource Planning collection.
/// </summary>
public sealed class CapacityProfileStore : DocumentCatalog<CapacityProfile, CapacityProfileIndex>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="CapacityProfileStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public CapacityProfileStore(ISession session)
        : base(session)
    {
        CollectionName = ResourcePlanningConstants.CollectionName;
    }

    /// <summary>
    /// Finds the profile of a staff member.
    /// </summary>
    /// <param name="staffMemberId">The staff member.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The profile, or <see langword="null"/>.</returns>
    public async Task<CapacityProfile> FindByStaffMemberAsync(string staffMemberId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(staffMemberId))
        {
            return null;
        }

        var profile = await Session.Query<CapacityProfile, CapacityProfileIndex>(index => index.StaffMemberId == staffMemberId, collection: CollectionName)
            .FirstOrDefaultAsync(cancellationToken);

        return profile is null ? null : await LoadedAsync(profile);
    }

    /// <summary>
    /// Gets the profiles of staff members.
    /// </summary>
    /// <param name="staffMemberIds">The staff members.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The profiles found, by staff member.</returns>
    public async Task<IReadOnlyDictionary<string, CapacityProfile>> GetByStaffMembersAsync(IReadOnlyCollection<string> staffMemberIds, CancellationToken cancellationToken = default)
    {
        var ids = staffMemberIds?.Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToArray() ?? [];

        if (ids.Length == 0)
        {
            return new Dictionary<string, CapacityProfile>(StringComparer.Ordinal);
        }

        var profiles = await LoadedAsync(await Session.Query<CapacityProfile, CapacityProfileIndex>(index => index.StaffMemberId.IsIn(ids), collection: CollectionName)
            .ListAsync(cancellationToken));

        return profiles
            .GroupBy(profile => profile.StaffMemberId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
    }
}
