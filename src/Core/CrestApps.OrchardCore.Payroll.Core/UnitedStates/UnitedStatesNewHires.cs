using System.Globalization;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Staff.Models;

namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates;

/// <summary>
/// What the United States ask of an employer who hires: who is a new hire, and how many days each state gives to report
/// one. Both are <see cref="NewHireReportingRule"/> records, each from an official document; a state without one has no due
/// date here.
/// </summary>
public static class UnitedStatesNewHires
{
    private const string Country = "US";

    /// <summary>
    /// Gets the last day to report a hire.
    /// </summary>
    /// <param name="rules">The rules on record.</param>
    /// <param name="jurisdiction">The state, such as US-CA.</param>
    /// <param name="hiredOn">The day the person was hired.</param>
    /// <returns>The day, or <see langword="null"/> when the state has no rule on record for the day.</returns>
    public static DateOnly? DueDate(IEnumerable<NewHireReportingRule> rules, string jurisdiction, DateOnly hiredOn)
        => Find(rules, jurisdiction, hiredOn)?.Days is { } days ? hiredOn.AddDays(days) : null;

    /// <summary>
    /// Finds the days a staff member became a new hire: the first hire, and each return after at
    /// least the days away the country's rule says. With no such rule, each return is one, so none is left out.
    /// </summary>
    /// <param name="rules">The rules on record.</param>
    /// <param name="staffMember">The staff member.</param>
    /// <param name="history">Their employment history, in any order.</param>
    /// <param name="toLocalDay">Gets the day of a recorded change where the site is.</param>
    /// <returns>Each hire, with the last day of the employment before for a return.</returns>
    public static IReadOnlyList<(DateOnly HiredOn, DateOnly? LeftOn)> FindHires(IEnumerable<NewHireReportingRule> rules, StaffMember staffMember, IEnumerable<StaffHistoryEntry> history, Func<DateTime, DateOnly> toLocalDay)
    {
        ArgumentNullException.ThrowIfNull(staffMember);
        ArgumentNullException.ThrowIfNull(history);
        ArgumentNullException.ThrowIfNull(toLocalDay);

        var returns = new List<(DateOnly HiredOn, DateOnly LeftOn)>();
        DateOnly? lastDay = null;
        var gone = false;

        // A status and a last working day changed in one save have one time: the status comes first.
        foreach (var entry in history
            .Where(entry => entry.Field is StaffHistoryFields.Status or StaffHistoryFields.TerminationDate)
            .OrderBy(entry => entry.ChangedUtc)
            .ThenBy(entry => entry.Field == StaffHistoryFields.Status ? 0 : 1))
        {
            if (entry.Field == StaffHistoryFields.TerminationDate)
            {
                if (DateOnly.TryParseExact(entry.To, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var planned))
                {
                    lastDay = planned;
                }
                else if (!gone)
                {
                    lastDay = null;
                }

                continue;
            }

            if (entry.To == nameof(StaffStatus.Terminated))
            {
                gone = true;
                lastDay ??= toLocalDay(entry.ChangedUtc);
            }
            else if (gone)
            {
                gone = false;
                returns.Add((toLocalDay(entry.ChangedUtc), lastDay.Value));
                lastDay = null;
            }
        }

        var hires = new List<(DateOnly HiredOn, DateOnly? LeftOn)>();

        // The hire date on the record is the last return's when it was changed with it, else the first hire's.
        if (staffMember.HireDate is { } hired)
        {
            if (returns.Count > 0 && hired > returns[returns.Count - 1].LeftOn)
            {
                returns[returns.Count - 1] = (hired, returns[returns.Count - 1].LeftOn);
            }
            else
            {
                hires.Add((hired, null));
            }
        }

        hires.AddRange(returns
            .Where(item => item.HiredOn.DayNumber - item.LeftOn.DayNumber >= (Find(rules, Country, item.HiredOn)?.DaysAway ?? 0))
            .Select(item => (item.HiredOn, (DateOnly?)item.LeftOn)));

        return hires;
    }

    private static NewHireReportingRule Find(IEnumerable<NewHireReportingRule> rules, string jurisdiction, DateOnly day)
    {
        ArgumentNullException.ThrowIfNull(rules);

        return rules
            .Where(rule => string.Equals(rule.Jurisdiction, jurisdiction, StringComparison.OrdinalIgnoreCase) && rule.AppliesOn(day))
            .MaxBy(rule => rule.FirstDay ?? DateOnly.MinValue);
    }
}
