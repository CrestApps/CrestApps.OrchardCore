namespace CrestApps.OrchardCore.ReferenceCompany;

/// <summary>
/// The periods an agreement is billed for, each at its end, and what they come to with tax.
/// </summary>
internal static class AgreementBilling
{
    public static IEnumerable<(DateOnly Day, decimal Total)> Periods(ReferenceTables tables, ReferenceRow agreement, DateOnly last)
    {
        var starts = agreement.Date("startsOn").Value;
        var ends = agreement.Date("endsOn") ?? DateOnly.MaxValue;
        var nets = new SortedDictionary<DateOnly, Dictionary<decimal, decimal>>();

        foreach (var line in tables["agreement-lines"].Where(line => line["agreement"] == agreement.Key))
        {
            var months = line["frequency"] switch
            {
                "Month" => 1,
                "Quarter" => 3,
                _ => throw new InvalidOperationException($"The calculator has no frequency '{line["frequency"]}'."),
            };

            if (line["timing"] != "Arrears")
            {
                throw new InvalidOperationException("The calculator bills agreements at the end of a period only.");
            }

            // Periods follow the calendar, not the day the agreement started on.
            var from = new DateOnly(starts.Year, ((starts.Month - 1) / months * months) + 1, 1);

            for (; from <= ends; from = from.AddMonths(months))
            {
                var to = from.AddMonths(months).AddDays(-1);

                if (to > last)
                {
                    break;
                }

                var amount = line.Number("quantity") * line.Number("unitPrice");
                var (first, final) = (from > starts ? from : starts, to < ends ? to : ends);

                if (line["proRata"] == "Daily")
                {
                    amount = amount * (final.DayNumber - first.DayNumber + 1) / (to.DayNumber - from.DayNumber + 1);
                }

                var rate = line.NumberOrNull("taxPercent") ?? 0m;

                nets.TryAdd(to, []);
                nets[to][rate] = nets[to].GetValueOrDefault(rate) + Round(amount);
            }
        }

        return nets.Select(entry => (entry.Key, entry.Value.Sum(net => net.Value + Round(net.Value * net.Key / 100m))));
    }

    private static decimal Round(decimal amount)
        => Math.Round(amount, 2, MidpointRounding.AwayFromZero);
}
