using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using CrestApps.OrchardCore.Payroll.Models;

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

    private async Task<bool> InputsChangedAsync(PayRun run, CancellationToken cancellationToken)
        => !string.IsNullOrEmpty(run.InputsVersion) && run.InputsVersion != VersionOf(await _inputs.ListByRunAsync(run.ItemId, cancellationToken));

    private static string VersionOf(IEnumerable<PayRunInput> inputs)
    {
        static string Number(decimal? value)
            => value?.ToString("G29", CultureInfo.InvariantCulture);

        var text = string.Join('\n', inputs.OrderBy(input => input.ItemId, StringComparer.Ordinal)
            .Select(input => string.Create(CultureInfo.InvariantCulture, $"{input.ItemId}|{input.StaffMemberId}|{input.PayCodeId}|{input.Date:O}|{Number(input.Hours)}|{Number(input.Rate)}|{Number(input.Amount)}|{input.EarnedFrom:O}|{input.EarnedTo:O}|{input.IsNet}")));

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }
}
