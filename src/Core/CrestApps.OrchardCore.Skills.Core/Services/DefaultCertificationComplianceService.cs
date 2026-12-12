using CrestApps.OrchardCore.Skills.Core.Models;
using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Skills.Services;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Skills.Core.Services;

/// <summary>
/// The default <see cref="ICertificationComplianceService"/>: works out who a requirement applies to from the user's
/// roles and the requirement's user audience, and what they hold from their certificates and those of the records
/// linked to their user.
/// </summary>
internal sealed class DefaultCertificationComplianceService : ICertificationComplianceService
{
    private const int PageSize = 500;

    private readonly IRequiredCertificationManager _requirements;
    private readonly ICertificationManager _certifications;
    private readonly ICertificationRecordService _records;
    private readonly RequiredCertificationCoverageStore _coverages;
    private readonly CertificateHolderUsers _holders;
    private readonly IServiceProvider _services;
    private readonly ILocalClock _localClock;

    public DefaultCertificationComplianceService(
        IRequiredCertificationManager requirements,
        ICertificationManager certifications,
        ICertificationRecordService records,
        RequiredCertificationCoverageStore coverages,
        CertificateHolderUsers holders,
        IServiceProvider services,
        ILocalClock localClock)
    {
        _requirements = requirements;
        _certifications = certifications;
        _records = records;
        _coverages = coverages;
        _holders = holders;
        _services = services;
        _localClock = localClock;
    }

    public async Task<CertificationCompliance> CheckAsync(string userId, CancellationToken cancellationToken = default)
    {
        var compliance = new CertificationCompliance { UserId = userId };

        if (string.IsNullOrEmpty(userId))
        {
            return compliance;
        }

        var today = await TodayAsync();
        var roles = await RolesOfAsync(userId);
        var records = await RecordsOfAsync(userId, cancellationToken);
        var standings = new List<RequiredCertificationStanding>();

        foreach (var requirement in await _requirements.GetEnabledAsync(cancellationToken))
        {
            if (await CoversAsync(requirement, userId, roles, cancellationToken))
            {
                standings.Add(await StandingAsync(requirement, userId, records, today, cancellationToken));
            }
        }

        compliance.Standings = standings;

        return compliance;
    }

    public async Task<RequiredCertificationStanding> CheckAsync(string userId, string requirementId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(userId) || string.IsNullOrEmpty(requirementId))
        {
            return null;
        }

        var requirement = await _requirements.FindByIdAsync(requirementId, cancellationToken);

        if (requirement is null || !requirement.Enabled || !await CoversAsync(requirement, userId, await RolesOfAsync(userId), cancellationToken))
        {
            return null;
        }

        return await StandingAsync(requirement, userId, await RecordsOfAsync(userId, cancellationToken), await TodayAsync(), cancellationToken);
    }

    public async Task<(int Count, IReadOnlyList<RequiredCertificationStanding> Items)> PageAsync(string requirementId, CertificationComplianceState? state, int skip, int take, CancellationToken cancellationToken = default)
    {
        var requirement = string.IsNullOrEmpty(requirementId) ? null : await _requirements.FindByIdAsync(requirementId, cancellationToken);

        if (requirement is null || !requirement.Enabled)
        {
            return (0, []);
        }

        var today = await TodayAsync();
        var certification = await _certifications.FindByIdAsync(requirement.CertificationId, cancellationToken);
        var coverages = (await _coverages.ListByRequirementAsync(requirement.ItemId, cancellationToken))
            .GroupBy(coverage => coverage.UserId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Min(coverage => coverage.CoveredOn), StringComparer.Ordinal);

        // Every certificate of the certification is read once, rather than the certificates of each person.
        var bySubject = (await RecordsOfCertificationAsync(requirement.CertificationId, cancellationToken))
            .GroupBy(record => record.Subject)
            .ToDictionary(group => group.Key, group => group.ToArray());

        var standings = new List<RequiredCertificationStanding>();

        foreach (var userId in await ListCoveredUserIdsAsync(requirement, cancellationToken))
        {
            var records = new List<CertificationRecord>();

            foreach (var subject in await _holders.GetSubjectsAsync(userId, cancellationToken))
            {
                if (bySubject.TryGetValue(subject, out var held))
                {
                    records.AddRange(held);
                }
            }

            var standing = Evaluate(requirement, certification, userId, records, coverages.TryGetValue(userId, out var coveredOn) ? coveredOn : today, today);

            if (state is null || standing.State == state)
            {
                standings.Add(standing);
            }
        }

        var ordered = standings
            .OrderByDescending(standing => standing.State)
            .ThenBy(standing => standing.UserId, StringComparer.Ordinal)
            .ToArray();

        return (ordered.Length, ordered.Skip(Math.Max(0, skip)).Take(Math.Max(0, take)).ToArray());
    }

    public async Task<IReadOnlyList<string>> ListCoveredUserIdsAsync(RequiredCertification requirement, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(requirement);

        var userIds = new HashSet<string>(StringComparer.Ordinal);

        if (requirement.Roles?.Count > 0 && _services.GetService<UserManager<IUser>>() is { } userManager)
        {
            foreach (var role in requirement.Roles.Where(role => !string.IsNullOrWhiteSpace(role)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                foreach (var user in await userManager.GetUsersInRoleAsync(role))
                {
                    if (await userManager.GetUserIdAsync(user) is { Length: > 0 } id)
                    {
                        userIds.Add(id);
                    }
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(requirement.AudienceName) && _services.GetService<IUserAudienceService>() is { } audiences)
        {
            for (var skip = 0; ; skip += PageSize)
            {
                var (count, members) = await audiences.GetMembersAsync(requirement.AudienceName, skip, PageSize, cancellationToken);

                userIds.UnionWith(members.Where(member => !string.IsNullOrEmpty(member)));

                if (members.Count < PageSize || skip + PageSize >= count)
                {
                    break;
                }
            }
        }

        return userIds.Order(StringComparer.Ordinal).ToArray();
    }

    public async Task<CertificationHolding> GetHoldingAsync(string userId, string certificationId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(userId) || string.IsNullOrEmpty(certificationId))
        {
            return new CertificationHolding(null, null);
        }

        return Hold(await RecordsOfAsync(userId, cancellationToken), certificationId, await TodayAsync());
    }

    public Task<IReadOnlyList<string>> GetHolderUserIdsAsync(CertificationRecord record, CancellationToken cancellationToken = default)
        => _holders.GetUserIdsAsync(record, cancellationToken);

    /// <summary>
    /// Records the day each person a requirement applies to came under it, for a requirement that counts its due day
    /// from it, and forgets the people it no longer applies to, so they start again if it applies to them later.
    /// </summary>
    /// <param name="requirement">The requirement.</param>
    /// <param name="today">The local day.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many people came under the requirement.</returns>
    internal async Task<int> RecordCoverageAsync(RequiredCertification requirement, DateOnly today, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(requirement);

        var existing = await _coverages.ListByRequirementAsync(requirement.ItemId, cancellationToken);

        if (!requirement.Enabled || requirement.DueRule != RequiredCertificationDueRule.DaysAfterCovered)
        {
            foreach (var coverage in existing)
            {
                await _coverages.DeleteAsync(coverage, cancellationToken);
            }

            return 0;
        }

        var covered = (await ListCoveredUserIdsAsync(requirement, cancellationToken)).ToHashSet(StringComparer.Ordinal);
        var known = new HashSet<string>(StringComparer.Ordinal);
        var added = 0;

        foreach (var coverage in existing)
        {
            if (!covered.Contains(coverage.UserId) || !known.Add(coverage.UserId))
            {
                await _coverages.DeleteAsync(coverage, cancellationToken);
            }
        }

        foreach (var userId in covered.Where(userId => !known.Contains(userId)))
        {
            await _coverages.CreateAsync(new RequiredCertificationCoverage
            {
                RequirementId = requirement.ItemId,
                UserId = userId,
                CoveredOn = today,
            }, cancellationToken);
            added++;
        }

        return added;
    }

    /// <summary>
    /// Works out a person's standing under a requirement from the certificates they hold.
    /// </summary>
    internal static RequiredCertificationStanding Evaluate(
        RequiredCertification requirement,
        Certification certification,
        string userId,
        IEnumerable<CertificationRecord> records,
        DateOnly coveredOn,
        DateOnly today)
    {
        var holding = Hold(records, requirement.CertificationId, today);
        var standing = new RequiredCertificationStanding
        {
            Requirement = requirement,
            Certification = certification,
            UserId = userId,
            ValidRecord = holding.ValidRecord,
            PendingRecord = holding.PendingRecord,
        };

        if (holding.ValidRecord is { } valid)
        {
            standing.State = requirement.ExpiringDays > 0 && valid.ExpiresOn is { } expiresOn && expiresOn <= today.AddDays(requirement.ExpiringDays)
                ? CertificationComplianceState.Expiring
                : CertificationComplianceState.Met;

            return standing;
        }

        standing.DueOn = requirement.DueRule switch
        {
            RequiredCertificationDueRule.FixedDate => requirement.DueDate,
            RequiredCertificationDueRule.DaysAfterCovered => coveredOn.AddDays(Math.Max(0, requirement.DueDays)),
            _ => null,
        };

        standing.State = standing.DueOn is { } dueOn && today <= dueOn
            ? CertificationComplianceState.Due
            : CertificationComplianceState.Missing;

        return standing;
    }

    private static CertificationHolding Hold(IEnumerable<CertificationRecord> records, string certificationId, DateOnly today)
    {
        var ofCertification = records
            .Where(record => string.Equals(record.CertificationId, certificationId, StringComparison.Ordinal))
            .ToArray();

        // A renewal leaves two valid certificates for a while: the one that lasts longest counts.
        var valid = ofCertification
            .Where(record => record.IsValidOn(today))
            .OrderByDescending(record => record.ExpiresOn ?? DateOnly.MaxValue)
            .FirstOrDefault();

        var pending = valid is null
            ? ofCertification.Where(record => record.Status == CertificationStatus.Pending).OrderByDescending(record => record.CreatedUtc).FirstOrDefault()
            : null;

        return new CertificationHolding(valid, pending);
    }

    private async Task<RequiredCertificationStanding> StandingAsync(RequiredCertification requirement, string userId, IReadOnlyList<CertificationRecord> records, DateOnly today, CancellationToken cancellationToken)
    {
        var certification = await _certifications.FindByIdAsync(requirement.CertificationId, cancellationToken);
        var coveredOn = requirement.DueRule == RequiredCertificationDueRule.DaysAfterCovered
            ? (await _coverages.FindAsync(requirement.ItemId, userId, cancellationToken))?.CoveredOn ?? today
            : today;

        return Evaluate(requirement, certification, userId, records, coveredOn, today);
    }

    private async Task<bool> CoversAsync(RequiredCertification requirement, string userId, IReadOnlyCollection<string> roles, CancellationToken cancellationToken)
    {
        if (requirement.Roles?.Any(role => roles.Contains(role, StringComparer.OrdinalIgnoreCase)) == true)
        {
            return true;
        }

        return !string.IsNullOrWhiteSpace(requirement.AudienceName)
            && _services.GetService<IUserAudienceService>() is { } audiences
            && await audiences.IsMemberAsync(requirement.AudienceName, userId, cancellationToken);
    }

    private async Task<IReadOnlyCollection<string>> RolesOfAsync(string userId)
    {
        if (_services.GetService<UserManager<IUser>>() is not { } userManager || await userManager.FindByIdAsync(userId) is not { } user)
        {
            return [];
        }

        return (await userManager.GetRolesAsync(user)).ToArray();
    }

    private async Task<IReadOnlyList<CertificationRecord>> RecordsOfAsync(string userId, CancellationToken cancellationToken)
    {
        var records = new List<CertificationRecord>();

        foreach (var subject in await _holders.GetSubjectsAsync(userId, cancellationToken))
        {
            records.AddRange(await _records.GetForSubjectAsync(subject, cancellationToken));
        }

        return records;
    }

    private async Task<IReadOnlyList<CertificationRecord>> RecordsOfCertificationAsync(string certificationId, CancellationToken cancellationToken)
    {
        var records = new List<CertificationRecord>();
        var query = new CertificationRecordQuery { CertificationId = certificationId };

        for (var skip = 0; ; skip += PageSize)
        {
            var (count, page) = await _records.PageAsync(query, skip, PageSize, cancellationToken);

            records.AddRange(page);

            if (page.Count < PageSize || skip + PageSize >= count)
            {
                break;
            }
        }

        return records;
    }

    private async Task<DateOnly> TodayAsync()
        => DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);
}
