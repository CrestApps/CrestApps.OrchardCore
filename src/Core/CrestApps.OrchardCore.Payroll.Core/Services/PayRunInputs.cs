using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using OrchardCore.Locking;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

// What a run does with what was entered on it: hours left for a later run, and a change since it was calculated.
public sealed partial class DefaultPayRunService
{
    // A time sheet that comes in later than this is paid with an input of its own.
    private const int DaysHoursAreLeft = 366;

    /// <inheritdoc/>
    public async Task<bool> PaysAsync(PayRun run, string staffMemberId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(run);

        return (await ProfilesAsync(run, cancellationToken)).Any(profile => profile.StaffMemberId == staffMemberId);
    }

    /// <inheritdoc/>
    public async Task<PayRunResult> SettleLeftHoursAsync(PayRun run, string staffMemberId, string leftByRunId, ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentException.ThrowIfNullOrEmpty(staffMemberId);

        var result = new PayRunResult();

        // Every run that could pay the hours waits: one that is paying them now would pay what is marked here as paid.
        var lockers = new List<ILocker>();

        try
        {
            var others = await ListRunsThatCanPayLeftHoursAsync(run, cancellationToken);

            foreach (var id in others)
            {
                var (locker, locked) = await _locks.TryAcquireLockAsync("Payroll:PayRun:" + id, _lockTimeout, _lockExpiration);

                if (!locked)
                {
                    result.Errors.Add(S["A pay run that could pay these hours is being worked on. Try again in a moment."]);

                    return result;
                }

                lockers.Add(locker);
            }

            // While it waited for the locks, the run may have paid the hours.
            if (!run.IsOpen || (await StoredRunAsync(run.ItemId, cancellationToken)) is { IsOpen: false })
            {
                result.Errors.Add(S["The pay run was processed or cancelled."]);

                return result;
            }

            // Another run that is being processed, or was while this waited, has the hours on its pay statements.
            foreach (var id in others.Where(id => id != run.ItemId))
            {
                if (await StoredRunAsync(id, cancellationToken) is { IsOpen: false, Status: not PayRunStatus.Canceled })
                {
                    result.Errors.Add(S["Another pay run that could pay these hours was processed, or is being processed. Calculate this run again once it is done."]);

                    return result;
                }
            }

            await SettleAsync(await ListRunsThatLeftHoursAsync(run, cancellationToken), staffMemberId, leftByRunId, user, result, cancellationToken);
        }
        finally
        {
            for (var index = lockers.Count - 1; index >= 0; index--)
            {
                await lockers[index].DisposeAsync();
            }
        }

        return result;
    }

    private async Task SettleAsync(IReadOnlyList<PayRun> leftHours, string staffMemberId, string leftByRunId, ClaimsPrincipal user, PayRunResult result, CancellationToken cancellationToken)
    {
        var left = leftHours.FirstOrDefault(earlier => earlier.ItemId == leftByRunId && earlier.LeftForLaterIds.Contains(staffMemberId));

        if (left is null)
        {
            result.Errors.Add(S["These hours are not waiting any more. Calculate the run again."]);

            return;
        }

        var name = (await _staff.GetAsync([staffMemberId], cancellationToken)).GetValueOrDefault(staffMemberId)?.DisplayName ?? staffMemberId;

        // A period can have more runs that left the same hours, such as a regular one and a final one.
        foreach (var earlier in leftHours.Where(earlier => earlier.PeriodStart == left.PeriodStart && earlier.PeriodEnd == left.PeriodEnd && earlier.LeftForLaterIds.Contains(staffMemberId)))
        {
            earlier.LeftForLaterIds = [.. earlier.LeftForLaterIds.Where(id => id != staffMemberId)];
            await _runs.UpdateAsync(earlier, cancellationToken: cancellationToken);
            await TellAsync(earlier, PayRunChangeKind.LeftHoursSettled, user, S["The hours of {0} that the run left for later were marked as paid another way.", name], cancellationToken);
        }

        await Committer().CommitAsync(cancellationToken);
    }

    // In one order, so that two people doing this at once don't wait for each other.
    private async Task<IReadOnlyList<string>> ListRunsThatCanPayLeftHoursAsync(PayRun run, CancellationToken cancellationToken)
        => [.. (await _runs.ListByPayDateAsync(run.EmployerId, run.PayDate.AddDays(-DaysHoursAreLeft), run.PayDate.AddDays(DaysHoursAreLeft), cancellationToken))
            .Where(other => other.IsRegular && (other.IsOpen || other.Status == PayRunStatus.Processing))
            .Select(other => other.ItemId)
            .Append(run.ItemId)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)];

    // 0 hours and nothing else: the others are paid now, and this person's hours when they are known.
    private static bool AreLeftForLater(IEnumerable<PayRunInput> inputs)
    {
        var hours = inputs.Where(input => input.Hours is not null).Select(input => input.Hours.Value).ToList();

        return hours.Count > 0 && hours.All(value => value == 0);
    }

    // Only a run that was paid: one that is still open can take the hours itself.
    private async Task<IReadOnlyList<PayRun>> ListRunsThatLeftHoursAsync(PayRun run, CancellationToken cancellationToken)
        => !run.IsRegular
            ? []
            : [.. (await _runs.ListByPayDateAsync(run.EmployerId, run.PayDate.AddDays(-DaysHoursAreLeft), run.PayDate, cancellationToken))
                .Where(earlier => earlier.LeftForLaterIds.Count > 0 && earlier.IsRegular && !earlier.IsOpen && earlier.Status != PayRunStatus.Canceled && earlier.PeriodEnd < run.PeriodStart)
                .OrderBy(earlier => earlier.PeriodStart)];

    private List<PayRunIssue> IssuesOfUnpaidInputs(IReadOnlyList<PayRunInput> inputs, IReadOnlyList<EmployeePayProfile> profiles, HashSet<string> only)
    {
        var paid = profiles.Select(profile => profile.StaffMemberId).ToHashSet(StringComparer.Ordinal);

        return [.. inputs.Select(input => input.StaffMemberId)
            .Where(id => !paid.Contains(id) && only?.Contains(id) != false)
            .Distinct(StringComparer.Ordinal)
            .Select(id => new PayRunIssue { StaffMemberId = id, Message = S["The run has an input for them, and it doesn't pay them. Remove the input, or add it to a run that does."] })];
    }

    // The hours that this run pays besides its own. Someone who is left for later again is left with all of them.
    private static List<(DateOnly Start, DateOnly End)> EarlierPeriodsOf(string staffMemberId, IReadOnlyList<PayRunInput> inputs, IReadOnlyList<PayRun> leftHours)
        => AreLeftForLater(inputs)
            ? []
            : [.. leftHours.Where(earlier => earlier.LeftForLaterIds.Contains(staffMemberId)).Select(earlier => (earlier.PeriodStart, earlier.PeriodEnd)).Distinct()];

    private async Task<bool> InputsChangedAsync(PayRun run, CancellationToken cancellationToken)
    {
        if (run.InputsVersions is null)
        {
            return false;
        }

        var now = VersionsOf(await _inputs.ListByRunAsync(run.ItemId, cancellationToken), await ProfilesAsync(run, cancellationToken), await ListRunsThatLeftHoursAsync(run, cancellationToken));

        return now.Count != run.InputsVersions.Count || now.Any(version => !run.InputsVersions.TryGetValue(version.Key, out var calculated) || calculated != version.Value);
    }

    // Writes down what a calculation knew. One for a few people says nothing about the others, whose pay may still be
    // worked out from older inputs.
    private static void StampInputs(PayRun run, IReadOnlyCollection<PayRunInput> entered, IReadOnlyList<EmployeePayProfile> profiles, IReadOnlyList<PayRun> leftHours, HashSet<string> only)
    {
        var left = run.IsRegular ? entered.GroupBy(input => input.StaffMemberId).Where(AreLeftForLater).Select(inputs => inputs.Key) : [];
        var versions = VersionsOf(entered, profiles, leftHours);

        if (only is null)
        {
            run.LeftForLaterIds = [.. left];
            run.InputsVersions = versions;

            return;
        }

        run.LeftForLaterIds = [.. run.LeftForLaterIds.Where(id => !only.Contains(id)), .. left.Where(only.Contains)];

        if (run.InputsVersions is not null)
        {
            run.InputsVersions = run.InputsVersions.Where(version => !only.Contains(version.Key))
                .Concat(versions.Where(version => only.Contains(version.Key)))
                .ToDictionary(StringComparer.Ordinal);
        }
    }

    // Hours left for someone the run doesn't pay, such as by a run of another pay schedule, don't change what it pays.
    private static Dictionary<string, string> VersionsOf(IEnumerable<PayRunInput> inputs, IReadOnlyList<EmployeePayProfile> profiles, IReadOnlyList<PayRun> leftHours)
    {
        var byPerson = inputs.ToLookup(input => input.StaffMemberId ?? string.Empty, StringComparer.Ordinal);

        return byPerson.Select(person => person.Key)
            .Union(profiles.Select(profile => profile.StaffMemberId).Where(id => leftHours.Any(run => run.LeftForLaterIds.Contains(id))), StringComparer.Ordinal)
            .ToDictionary(id => id, id => VersionOf(byPerson[id], leftHours.Where(run => run.LeftForLaterIds.Contains(id)).Select(run => run.ItemId)), StringComparer.Ordinal);
    }

    private static string VersionOf(IEnumerable<PayRunInput> inputs, IEnumerable<string> runsThatLeftHours)
    {
        static string Number(decimal? value)
            => value?.ToString("G29", CultureInfo.InvariantCulture);

        var text = string.Join('\n', inputs.OrderBy(input => input.ItemId, StringComparer.Ordinal)
            .Select(input => string.Create(CultureInfo.InvariantCulture, $"{input.ItemId}|{input.StaffMemberId}|{input.PayCodeId}|{input.Date:O}|{Number(input.Hours)}|{Number(input.Rate)}|{Number(input.Amount)}|{input.EarnedFrom:O}|{input.EarnedTo:O}|{input.IsNet}"))
            .Concat(runsThatLeftHours.Order(StringComparer.Ordinal)));

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }
}
