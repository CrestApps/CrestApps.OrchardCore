using System.Globalization;
using CrestApps.Core;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Workforce.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Workforce.Core.Services;

/// <summary>
/// Finds the people of a pay run whose hours it would leave out: someone paid by the hour without a time sheet for the
/// period, a time sheet that is not locked yet, and someone who worked and whom no active pay profile pays.
/// </summary>
internal sealed class TimesheetPayRunIssueSource : IPayRunIssueSource
{
    private readonly TimesheetStore _timesheets;
    private readonly IStaffDirectory _staff;
    private readonly IPayProfileManager _profiles;
    private readonly IEmployerManager _employers;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TimesheetPayRunIssueSource"/> class.
    /// </summary>
    /// <param name="timesheets">The time sheets.</param>
    /// <param name="staff">The staff directory, for how people are paid.</param>
    /// <param name="profiles">The pay profiles.</param>
    /// <param name="employers">The employers.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TimesheetPayRunIssueSource(
        TimesheetStore timesheets,
        IStaffDirectory staff,
        IPayProfileManager profiles,
        IEmployerManager employers,
        IStringLocalizer<TimesheetPayRunIssueSource> stringLocalizer)
    {
        _timesheets = timesheets;
        _staff = staff;
        _profiles = profiles;
        _employers = employers;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<PayRunIssue>> GetIssuesAsync(PayRunIssueContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var run = context.Run;

        // A bonus run, a contractor run or a reversal takes no hours from time sheets.
        if (!run.IsRegular)
        {
            return [];
        }

        // Everyone's time sheets, to find who is not in the run. A run for chosen people leaves the others out on purpose.
        var isForEveryone = context.StaffMemberIds is null && run.StaffMemberIds.Count == 0;
        var profiles = context.Profiles.Where(profile => context.StaffMemberIds?.Contains(profile.StaffMemberId) != false).ToList();
        var paid = context.Profiles.Select(profile => profile.StaffMemberId).ToHashSet(StringComparer.Ordinal);
        var timesheets = await _timesheets.ListStartingInAsync(run.PeriodStart, run.PeriodEnd, isForEveryone ? null : [.. profiles.Select(profile => profile.StaffMemberId)], cancellationToken);
        var byPerson = timesheets.ToLookup(timesheet => timesheet.WorkerId, StringComparer.Ordinal);
        var staff = await _staff.GetAsync(profiles.Select(profile => profile.StaffMemberId), cancellationToken);
        var typedHours = context.Inputs.Where(input => input.Hours is not null).ToLookup(input => input.StaffMemberId, input => input.Hours.Value, StringComparer.Ordinal);
        var issues = new List<PayRunIssue>();

        foreach (var profile in profiles)
        {
            if (profile.WorkerType == PayWorkerType.Contractor || !staff.TryGetValue(profile.StaffMemberId, out var person))
            {
                continue;
            }

            var isHourly = !person.TryGet<StaffPayRates>(out var pay) || pay.PayBasis != StaffPayBasis.Salary;

            // The hours of someone with a salary change nothing, unless they are paid overtime.
            if (!isHourly && profile.OvertimeStatus == OvertimeStatus.Exempt)
            {
                continue;
            }

            // Typing 0 hours pays the others now: once the time sheet is locked, the next run pays its hours. Any other number
            // would be paid again then.
            var isLeftForLater = typedHours.Contains(profile.StaffMemberId) && typedHours[profile.StaffMemberId].All(hours => hours == 0);

            foreach (var timesheet in byPerson[profile.StaffMemberId].Where(_ => !isLeftForLater).OrderBy(timesheet => timesheet.PeriodStart))
            {
                if (Describe(timesheet.Status) is { } problem)
                {
                    issues.Add(new PayRunIssue { StaffMemberId = profile.StaffMemberId, Message = S["{0} To pay the others now, choose 'Pay in a later run'. Their hours are paid in the next run after the time sheet is locked.", problem], IsBlocker = true, CanPayLater = true });
                }
            }

            if (isHourly && !byPerson.Contains(profile.StaffMemberId) && !typedHours.Contains(profile.StaffMemberId) && WorkedIn(person, run))
            {
                issues.Add(new PayRunIssue
                {
                    StaffMemberId = profile.StaffMemberId,
                    Message = S["There is no time sheet for the period. Add one, or enter the hours on the run: 0 when they didn't work."],
                    IsBlocker = true,
                });
            }
        }

        await AddLeftHoursAsync(context, profiles, issues, cancellationToken);

        if (isForEveryone)
        {
            var left = timesheets.Where(timesheet => !paid.Contains(timesheet.WorkerId) && timesheet.TotalHours > 0 && IsOnSchedule(timesheet, run));

            await AddUnpaidAsync(run, [.. left.Select(timesheet => timesheet.WorkerId).Distinct(StringComparer.Ordinal)], issues, cancellationToken);
        }

        return issues;
    }

    // What earlier runs left for later: the hours this run pays now, and those it can't pay yet.
    private async Task AddLeftHoursAsync(PayRunIssueContext context, List<EmployeePayProfile> profiles, List<PayRunIssue> issues, CancellationToken cancellationToken)
    {
        var told = new HashSet<string>(StringComparer.Ordinal);
        var typedHours = context.Inputs.Where(input => input.Hours is not null).ToLookup(input => input.StaffMemberId, input => input.Hours.Value, StringComparer.Ordinal);

        foreach (var earlier in context.RunsThatLeftHours)
        {
            // Who is left for later again keeps waiting for these hours too.
            var people = profiles.Select(profile => profile.StaffMemberId)
                .Where(id => earlier.LeftForLaterIds.Contains(id) && (!typedHours.Contains(id) || typedHours[id].Any(hours => hours != 0)))
                .ToArray();

            if (people.Length == 0)
            {
                continue;
            }

            var timesheets = (await _timesheets.ListStartingInAsync(earlier.PeriodStart, earlier.PeriodEnd, people, cancellationToken)).Where(timesheet => told.Add(timesheet.ItemId));

            // One issue for what the run left of a person, however many time sheets that is: it is settled as a whole.
            foreach (var ofPerson in timesheets.GroupBy(timesheet => timesheet.WorkerId, StringComparer.Ordinal))
            {
                var messages = ofPerson.OrderBy(timesheet => timesheet.PeriodStart).Select(DescribeLeft).Where(message => message is not null).ToArray();

                if (messages.Length > 0)
                {
                    issues.Add(new PayRunIssue
                    {
                        StaffMemberId = ofPerson.Key,
                        Message = string.Join('\n', messages),
                        LeftByRunId = earlier.ItemId,
                        LeftFrom = earlier.PeriodStart,
                        LeftTo = earlier.PeriodEnd,
                    });
                }
            }
        }
    }

    private string DescribeLeft(Timesheet timesheet)
    {
        var period = S["{0} to {1}", timesheet.PeriodStart.ToString("d", CultureInfo.CurrentCulture), timesheet.PeriodEnd.ToString("d", CultureInfo.CurrentCulture)];

        if (Describe(timesheet.Status) is { } problem)
        {
            return S["The hours of {0} were left for later, and this run doesn't pay them yet. {1}", period, problem];
        }

        return timesheet.ExportBatchIds.Count == 0
            ? S["This run also pays the hours of {0}, which were left for later. If they were paid another way, don't pay them here.", period]
            : null;
    }

    private async Task AddUnpaidAsync(PayRun run, IReadOnlyList<string> workerIds, List<PayRunIssue> issues, CancellationToken cancellationToken)
    {
        if (workerIds.Count == 0)
        {
            return;
        }

        var profiles = (await _profiles.ListByEmployersAsync(null, cancellationToken)).ToLookup(profile => profile.StaffMemberId, StringComparer.Ordinal);

        // With more employers, nobody can tell whose employee a person without a pay profile is, and who prepares one
        // employer's pay may not hear of another's people.
        var isOnlyEmployer = (await _employers.GetAllAsync(cancellationToken)).Count() == 1;

        foreach (var workerId in workerIds)
        {
            var profile = profiles[workerId].FirstOrDefault(candidate => candidate.EmployerId == run.EmployerId);

            if (profile is { Status: PayProfileStatus.Active })
            {
                // Another schedule's run pays them.
                continue;
            }

            if (profile is not null)
            {
                issues.Add(new PayRunIssue { StaffMemberId = workerId, Message = S["They have hours in the period, and this run doesn't pay them: their pay profile is not active."] });
            }
            else if (isOnlyEmployer && !profiles.Contains(workerId))
            {
                issues.Add(new PayRunIssue { StaffMemberId = workerId, Message = S["They have hours in the period, and this run doesn't pay them: they have no pay profile."] });
            }
        }
    }

    private string Describe(TimesheetStatus status)
        => status switch
        {
            TimesheetStatus.Locked => null,
            TimesheetStatus.Submitted => S["The time sheet is waiting for approval."],
            TimesheetStatus.Approved => S["The time sheet is approved and not locked yet. Lock it to pay its hours."],
            TimesheetStatus.Rejected => S["The time sheet was sent back and not handed in again."],
            _ => S["The time sheet has not been handed in."],
        };

    private static bool IsOnSchedule(Timesheet timesheet, PayRun run)
        => string.IsNullOrEmpty(timesheet.PayPeriodCalendarId) || timesheet.PayPeriodCalendarId == run.PayScheduleId;

    private static bool WorkedIn(StaffMember person, PayRun run)
        => (person.HireDate is null || person.HireDate <= run.PeriodEnd) && (person.TerminationDate is null || person.TerminationDate >= run.PeriodStart);
}
