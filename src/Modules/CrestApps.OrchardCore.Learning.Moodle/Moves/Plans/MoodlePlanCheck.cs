using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Plans;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.SiteLimits;
using CrestApps.OrchardCore.SiteLimits.Core.Services;
using CrestApps.OrchardCore.SiteLimits.Models;
using CrestApps.OrchardCore.SiteLimits.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Plans;

/// <summary>
/// Compares a move with the limits of this site's plan: the people who learn in a month, the published courses and the
/// staff accounts.
/// </summary>
internal sealed class MoodlePlanCheck : IMoodlePlanCheck
{
    private static readonly TimeSpan _month = TimeSpan.FromDays(30);

    private readonly ISiteLimitService _limits;
    private readonly StaffAccounts _staff;
    private readonly ILookupNormalizer _normalizer;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodlePlanCheck"/> class.
    /// </summary>
    /// <param name="limits">The limits of this site.</param>
    /// <param name="staff">Says which roles open the admin.</param>
    /// <param name="normalizer">Normalizes the names of roles.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public MoodlePlanCheck(ISiteLimitService limits, StaffAccounts staff, ILookupNormalizer normalizer, IStringLocalizer<MoodlePlanCheck> stringLocalizer)
    {
        _limits = limits;
        _staff = staff;
        _normalizer = normalizer;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<MoodleNeed>> CountAsync(MoodleCarryContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        return
        [
            new() { Kind = LearningLimitKinds.Learners, Amount = await CountLearnersAsync(context, cancellationToken) },
            new() { Kind = LearningLimitKinds.PublishedCourses, Amount = await CountCoursesAsync(context, cancellationToken) },
            new() { Kind = SiteLimitKinds.Staff, Amount = await CountStaffAsync(context, cancellationToken) },
        ];
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<MoodlePlanRoom>> CompareAsync(MoodleRun work, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(work);

        var rooms = new List<MoodlePlanRoom>();

        foreach (var need in work.Needs)
        {
            if (await _limits.GetAsync(need.Kind, cancellationToken) is { Limit: { } limit } usage && Describe(need, limit, usage) is { } room)
            {
                rooms.Add(room);
            }
        }

        return rooms;
    }

    private MoodlePlanRoom Describe(MoodleNeed need, long limit, SiteUsage usage)
    {
        // The people who learn here already may be the ones of an earlier run, so they are not added.
        var total = need.Kind == LearningLimitKinds.Learners ? need.Amount : need.Amount + (usage.Used ?? 0);
        var over = Math.Min(need.Amount, total - limit);

        return need.Kind switch
        {
            LearningLimitKinds.Learners => new(
                S["Learners in a month"],
                total,
                limit,
                over > 0 ? S["Everybody moves and can go on learning. Once {0} people have learned something in a month, nobody new can enroll until the next month.", limit.ToString("N0")] : null),
            LearningLimitKinds.PublishedCourses => new(
                S["Published courses"],
                total,
                limit,
                over > 0 ? S.Plural(ToCount(over), "1 course stays a draft after the run.", "{0} courses stay drafts after the run.") : null),
            SiteLimitKinds.Staff => new(
                S["Staff accounts"],
                total,
                limit,
                over > 0 ? S.Plural(ToCount(over), "1 person moves without the role that opens the admin.", "{0} people move without the role that opens the admin.") : null),
            _ => null,
        };
    }

    // Moodle only keeps when somebody was there last, which says who was there in its last month.
    private static async Task<long> CountLearnersAsync(MoodleCarryContext context, CancellationToken cancellationToken)
    {
        var seen = new Dictionary<string, DateTime>(StringComparer.Ordinal);

        await foreach (var person in context.Source.ReadAsync(MoodleTables.Users, cancellationToken))
        {
            if (person.GetTimeUtc("lastaccess") is { } seenUtc)
            {
                seen[person.Id] = seenUtc;
            }
        }

        if (seen.Count == 0)
        {
            return 0;
        }

        var sinceUtc = seen.Values.Max() - _month;
        var learners = new HashSet<string>(StringComparer.Ordinal);

        await foreach (var entry in context.ReadOutcomesAsync(MoodleTables.Enrolments, cancellationToken))
        {
            if (entry.Outcome.IsCarried() && entry.PersonId is { } person && seen.TryGetValue(person, out var seenUtc) && seenUtc >= sinceUtc)
            {
                learners.Add(person);
            }
        }

        return learners.Count;
    }

    private static async Task<long> CountCoursesAsync(MoodleCarryContext context, CancellationToken cancellationToken)
        => await context.ReadOutcomesAsync(MoodleLedgerKinds.PublishedCourses, cancellationToken).LongCountAsync(entry => entry.Outcome == ImportOutcome.Created, cancellationToken);

    private async Task<long> CountStaffAsync(MoodleCarryContext context, CancellationToken cancellationToken)
    {
        var roles = await _staff.GetRolesAsync();
        var people = new HashSet<string>(StringComparer.Ordinal);

        foreach (var kind in (string[])[MoodleTables.RoleAssignments, MoodleLedgerKinds.StaffSiteRoles])
        {
            await foreach (var entry in context.ReadOutcomesAsync(kind, cancellationToken))
            {
                // The line of a place on the staff of a course has the course, and the name of a role there.
                if (entry.Outcome is ImportOutcome.Created or ImportOutcome.Updated &&
                    entry.GroupId is null &&
                    entry.PersonId is { } person &&
                    entry.TargetVersion is { } role &&
                    roles.Contains(_normalizer.NormalizeName(role), StringComparer.OrdinalIgnoreCase))
                {
                    people.Add(person);
                }
            }
        }

        return people.Count;
    }

    private static int ToCount(long count)
        => (int)Math.Min(count, int.MaxValue);
}
