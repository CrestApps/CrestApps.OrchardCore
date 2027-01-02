using CrestApps.OrchardCore.Payroll.Core.TaxForms;
using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates.WageFiles;

/// <summary>
/// Counts the calendar weeks a state's wage report credits a person with: those in which they earned at least an amount.
/// </summary>
public static class StateCreditWeeks
{
    /// <summary>
    /// Counts the weeks, Sunday to Saturday, that end in a period. A statement has the pay of its whole pay period, so each
    /// day of it counts for the same part.
    /// </summary>
    /// <param name="statements">The person's final statements, with those paid after the period for work in it.</param>
    /// <param name="taxCode">The state's unemployment tax, whose wages count before its wage base.</param>
    /// <param name="wages">The least earned in a week that counts.</param>
    /// <param name="from">The first day of the period.</param>
    /// <param name="to">The last day of the period.</param>
    /// <returns>The number of weeks.</returns>
    public static int Count(IEnumerable<PayStatement> statements, string taxCode, decimal wages, DateOnly from, DateOnly to)
    {
        ArgumentNullException.ThrowIfNull(statements);

        var weeks = new Dictionary<DateOnly, decimal>();

        foreach (var statement in PayrollFilingSums.WithoutVoided(statements))
        {
            var days = statement.PeriodEnd.DayNumber - statement.PeriodStart.DayNumber + 1;
            var earned = PayrollFilingSums.Subject([statement], taxCode);

            if (days < 1 || earned == 0)
            {
                continue;
            }

            for (var day = statement.PeriodStart; day <= statement.PeriodEnd; day = day.AddDays(1))
            {
                var saturday = day.AddDays(DayOfWeek.Saturday - day.DayOfWeek);

                weeks[saturday] = weeks.GetValueOrDefault(saturday) + (earned / days);
            }
        }

        // The parts of an amount that doesn't divide evenly may add up to a hair less than it.
        return weeks.Count(week => week.Key >= from && week.Key <= to && Math.Round(week.Value, 2, MidpointRounding.AwayFromZero) >= wages);
    }
}
