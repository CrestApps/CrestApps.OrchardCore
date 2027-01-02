using System.Globalization;

namespace CrestApps.OrchardCore.ReferenceCompany;

/// <summary>
/// The days a recurring plan makes an invoice on, and what each comes to.
/// </summary>
internal static class RecurringPlans
{
    public static IEnumerable<(DateOnly Day, decimal Total)> Runs(ReferenceTables tables, ReferenceRow plan, DateOnly last)
    {
        var lines = tables["recurring-plan-lines"].Where(line => line["plan"] == plan.Key).ToList();
        var ends = plan.Date("endsOn") is { } end && end < last ? end : last;
        var run = 0;

        foreach (var day in Days(plan["rule"], plan.Date("startsOn").Value, ends))
        {
            // Each rise is on top of the one before, and the price of a unit is rounded.
            var factor = 1m;

            if (plan.NumberOrNull("increasePercent") is { } percent)
            {
                for (var rises = run / plan.Integer("increaseEveryRuns"); rises > 0; rises--)
                {
                    factor *= 1m + (percent / 100m);
                }
            }

            var total = lines.GroupBy(line => line.NumberOrNull("taxPercent") ?? 0m).Sum(group =>
            {
                var net = group.Sum(line => Round(line.Number("quantity") * Round(line.Number("unitPrice") * factor)));

                return net + Round(net * group.Key / 100m);
            });

            run++;

            yield return (day, total);
        }
    }

    // The rules in the tables: the given days of every month, of every few months, or of one month a year.
    private static IEnumerable<DateOnly> Days(string rule, DateOnly start, DateOnly last)
    {
        var parts = rule.Split(';').Select(part => part.Split('=')).ToDictionary(part => part[0], part => part[1], StringComparer.Ordinal);
        var days = parts["BYMONTHDAY"].Split(',').Select(day => int.Parse(day, CultureInfo.InvariantCulture)).ToList();
        var months = int.Parse(parts.GetValueOrDefault("INTERVAL", "1"), CultureInfo.InvariantCulture) * (parts["FREQ"] == "YEARLY" ? 12 : 1);
        var month = new DateOnly(start.Year, parts.TryGetValue("BYMONTH", out var only) ? int.Parse(only, CultureInfo.InvariantCulture) : start.Month, 1);

        for (; month <= last; month = month.AddMonths(months))
        {
            // A month without the day, such as 31 June, has no run.
            foreach (var day in days.Where(day => day <= DateTime.DaysInMonth(month.Year, month.Month)).Select(day => month.AddDays(day - 1)).Where(day => day >= start && day <= last))
            {
                yield return day;
            }
        }
    }

    private static decimal Round(decimal amount)
        => Math.Round(amount, 2, MidpointRounding.AwayFromZero);
}
