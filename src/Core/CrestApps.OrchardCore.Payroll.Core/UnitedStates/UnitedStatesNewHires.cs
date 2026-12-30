using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Staff.Models;

namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates;

/// <summary>
/// What the United States ask of an employer who hires: who is a new hire, and how many days each state gives to report
/// one. The days ship with the module, each from an official document of the state; a state that isn't in the data has no
/// due date here.
/// </summary>
public static class UnitedStatesNewHires
{
    /// <summary>
    /// The days a person must have been gone for to be a new hire again (Publication 15, "New hire reporting").
    /// </summary>
    public const int DaysAway = 60;

    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    private static readonly Lazy<IReadOnlyList<NewHireReportingRule>> _rules = new(Read);

    /// <summary>
    /// Gets the rules of the states.
    /// </summary>
    public static IReadOnlyList<NewHireReportingRule> Rules
        => _rules.Value;

    /// <summary>
    /// Gets the last day to report a hire.
    /// </summary>
    /// <param name="jurisdiction">The state, such as US-CA.</param>
    /// <param name="hiredOn">The day the person was hired.</param>
    /// <returns>The day, or <see langword="null"/> when the state's rule isn't in the data.</returns>
    public static DateOnly? DueDate(string jurisdiction, DateOnly hiredOn)
        => Rules.FirstOrDefault(rule => string.Equals(rule.Jurisdiction, jurisdiction, StringComparison.OrdinalIgnoreCase)) is { } found ? hiredOn.AddDays(found.Days) : null;

    /// <summary>
    /// Finds the days a staff member became a new hire: the first hire, and each return after at least
    /// <see cref="DaysAway"/> days.
    /// </summary>
    /// <param name="staffMember">The staff member.</param>
    /// <param name="history">Their employment history, in any order.</param>
    /// <param name="toLocalDay">Gets the day of a recorded change where the site is.</param>
    /// <returns>Each hire, with the last day of the employment before for a return.</returns>
    public static IReadOnlyList<(DateOnly HiredOn, DateOnly? LeftOn)> FindHires(StaffMember staffMember, IEnumerable<StaffHistoryEntry> history, Func<DateTime, DateOnly> toLocalDay)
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
            .Where(item => item.HiredOn.DayNumber - item.LeftOn.DayNumber >= DaysAway)
            .Select(item => (item.HiredOn, (DateOnly?)item.LeftOn)));

        return hires;
    }

    private static List<NewHireReportingRule> Read()
    {
        using var stream = typeof(UnitedStatesNewHires).Assembly.GetManifestResourceStream("CrestApps.OrchardCore.Payroll.Core.UnitedStates.new-hire-reporting.json");

        return JsonSerializer.Deserialize<List<NewHireReportingRule>>(stream, _json);
    }
}

/// <summary>
/// How many days a state gives to report a new hire.
/// </summary>
/// <param name="Jurisdiction">The state, such as US-CA.</param>
/// <param name="Days">The calendar days from the hire.</param>
/// <param name="Source">The official document, by its id in the register of tax sources.</param>
/// <param name="SourcePage">Where it says so.</param>
public sealed record NewHireReportingRule(string Jurisdiction, int Days, string Source, string SourcePage = null);
