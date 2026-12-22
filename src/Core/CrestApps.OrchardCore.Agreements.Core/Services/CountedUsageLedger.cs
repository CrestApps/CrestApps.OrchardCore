using CrestApps.OrchardCore.Agreements.Models;
using NodaTime;

namespace CrestApps.OrchardCore.Agreements.Core.Services;

/// <summary>
/// What closed periods and late adjustments counted already, by entry of usage, so nothing counts twice. The pieces of an
/// entry that was split are one entry, rounded together. An entry that is gone, or is shorter than what was counted for it,
/// gives the difference to another entry of the same person for the same work (<see cref="AgreementUsage.SourceRef"/>) on
/// the same day: deleted and typed in again, time counts only by what is beyond it. What else was removed stays counted.
/// One calculation of an agreement shares one ledger between its entitlements.
/// </summary>
internal sealed class CountedUsageLedger
{
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly Dictionary<string, decimal> _late = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Dictionary<DateTime, decimal>> _found = new(StringComparer.Ordinal);
    private readonly List<(DateTime From, DateTime To)> _read = [];
    private readonly DateTimeZone _zone;

    private ILookup<(AgreementUsageUnit, string, string, string, LocalDate), Entry> _spare;

    public CountedUsageLedger(IEnumerable<AgreementClosedPeriod> periods, IEnumerable<AgreementLateAdjustment> adjustments, DateTimeZone zone)
    {
        _zone = zone;
        var roundings = new Dictionary<string, int>(StringComparer.Ordinal);

        foreach (var period in periods)
        {
            roundings[period.Id ?? string.Empty] = period.RoundingMinutes;
            Add(EntitlementCalculator.UnitOf(period.Kind), period.Counted, period.RoundingMinutes);

            foreach (var usage in period.LateUsage ?? [])
            {
                AddLate(usage.PeriodId, usage.Amount);
            }
        }

        foreach (var adjustment in adjustments)
        {
            Add(EntitlementCalculator.UnitOf(adjustment.Kind), adjustment.Counted, roundings.GetValueOrDefault(adjustment.PeriodId ?? string.Empty));
            AddLate(adjustment.PeriodId, adjustment.Amount);
        }
    }

    /// <summary>
    /// Adds all the usage there is between two moments, before anything is taken.
    /// </summary>
    /// <param name="usage">The usage.</param>
    /// <param name="fromUtc">The first moment, in UTC.</param>
    /// <param name="toUtc">The moment after the last one, in UTC.</param>
    public void Read(IEnumerable<AgreementUsage> usage, DateTime fromUtc, DateTime toUtc)
    {
        _read.Add((fromUtc, toUtc));

        // The same entry can be read more than once, for two versions of the agreement.
        foreach (var group in usage.Where(entry => entry.Amount > 0).GroupBy(entry => (Key: KeyOf(entry), entry.StartUtc)))
        {
            if (!_found.TryGetValue(group.Key.Key, out var pieces))
            {
                _found[group.Key.Key] = pieces = [];
            }

            pieces[group.Key.StartUtc] = Math.Max(pieces.GetValueOrDefault(group.Key.StartUtc), group.Sum(entry => entry.Amount));
        }
    }

    /// <summary>
    /// Counts an entry: only what nothing counted yet.
    /// </summary>
    /// <param name="usage">The entry, or a piece of it.</param>
    /// <param name="roundingMinutes">What an entry of time is rounded up to.</param>
    /// <param name="takesSpare">Whether it uses up what was counted for time of the same person, work and day that is
    /// gone.</param>
    /// <returns>The amount, and the records to keep of it: together they are the amount. When the entry took over what was
    /// counted for another one, that one has a negative record.</returns>
    public (decimal Amount, List<AgreementCountedUsage> Records) Take(AgreementUsage usage, int roundingMinutes, bool takesSpare = true)
    {
        var own = CountedOf(usage.Unit, usage.Amount, roundingMinutes);
        var key = KeyOf(usage);

        // The pieces of an entry are rounded together, as the entry was before it was split.
        if (!_entries.TryGetValue(key, out var entry) && !string.IsNullOrEmpty(usage.EntryId))
        {
            _entries[key] = entry = new Entry { Unit = usage.Unit, Source = usage.Source, EntryId = usage.EntryId };
        }

        if (entry is not null)
        {
            entry.Taken += usage.Amount;
            own = Math.Max(0, CountedOf(usage.Unit, entry.Taken, roundingMinutes) - Math.Max(0, entry.Counted) - entry.Given);
            entry.Given += own;
        }

        if (own <= 0)
        {
            return (0, []);
        }

        var left = own;
        List<AgreementCountedUsage> records = [RecordOf(usage.Source, usage.EntryId, usage.SourceRef, usage.UserId, usage.StartUtc, own)];

        if (takesSpare && !string.IsNullOrEmpty(usage.SourceRef) && !string.IsNullOrEmpty(usage.UserId))
        {
            _spare ??= FindSpare();

            foreach (var other in _spare[(usage.Unit, usage.Source, usage.SourceRef, usage.UserId, DayOf(usage.StartUtc))].Where(other => other.Spare > 0 && !ReferenceEquals(other, entry)))
            {
                if (left <= 0)
                {
                    break;
                }

                var taken = Math.Min(left, other.Spare);
                other.Spare -= taken;
                left -= taken;
                records.Add(RecordOf(other.Source, other.EntryId, other.SourceRef, other.UserId, other.StartUtc, -taken));
            }
        }

        return (left, records);
    }

    /// <summary>
    /// Gives how much usage of a period was counted after it closed.
    /// </summary>
    /// <param name="periodId">The period.</param>
    /// <returns>The amount.</returns>
    public decimal LateOf(string periodId)
        => _late.GetValueOrDefault(periodId ?? string.Empty);

    /// <summary>
    /// Gives when the entry of a record starts now, or each of its pieces; none when it wasn't read.
    /// </summary>
    /// <param name="kind">The kind of entitlement that counted it.</param>
    /// <param name="counted">The record.</param>
    /// <returns>The moments, in UTC.</returns>
    public IEnumerable<DateTime> StartsOf(EntitlementKind kind, AgreementCountedUsage counted)
        => _found.TryGetValue(KeyOf(EntitlementCalculator.UnitOf(kind), counted), out var pieces) ? pieces.Keys : [];

    // What was counted for more than there is now, by the work it was for, who did it and on which day. An entry outside of
    // what was read may still be there. One counted before the person was kept gives nothing.
    private ILookup<(AgreementUsageUnit, string, string, string, LocalDate), Entry> FindSpare()
    {
        foreach (var (key, entry) in _entries.Where(pair => _read.Exists(range => pair.Value.StartUtc >= range.From && pair.Value.StartUtc < range.To)))
        {
            var there = _found.TryGetValue(key, out var pieces) ? pieces.Values.Sum() : 0;
            entry.Spare = Math.Max(0, entry.Counted - CountedOf(entry.Unit, there, entry.RoundingMinutes));
        }

        return _entries
            .Where(pair => pair.Value.Spare > 0 && !string.IsNullOrEmpty(pair.Value.SourceRef) && !string.IsNullOrEmpty(pair.Value.UserId))
            .OrderBy(pair => pair.Value.StartUtc)
            .ThenBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => pair.Value)
            .ToLookup(entry => (entry.Unit, entry.Source, entry.SourceRef, entry.UserId, DayOf(entry.StartUtc)));
    }

    private LocalDate DayOf(DateTime startUtc)
        => Instant.FromDateTimeUtc(DateTime.SpecifyKind(startUtc, DateTimeKind.Utc)).InZone(_zone).Date;

    private void Add(AgreementUsageUnit unit, List<AgreementCountedUsage> counted, int roundingMinutes)
    {
        foreach (var item in counted ?? [])
        {
            var key = KeyOf(unit, item);

            if (!_entries.TryGetValue(key, out var entry))
            {
                _entries[key] = entry = new Entry { Unit = unit, Source = item.Source, EntryId = item.EntryId };
            }

            entry.Counted += item.Amount;
            entry.RoundingMinutes = Math.Max(entry.RoundingMinutes, roundingMinutes);

            // It is known by where, whose and when it was last.
            if (entry.SourceRef is null || item.StartUtc >= entry.StartUtc)
            {
                entry.SourceRef = item.SourceRef;
                entry.UserId = item.UserId;
                entry.StartUtc = item.StartUtc;
            }
        }
    }

    private void AddLate(string periodId, decimal amount)
        => _late[periodId ?? string.Empty] = LateOf(periodId) + amount;

    private static decimal CountedOf(AgreementUsageUnit unit, decimal amount, int roundingMinutes)
        => unit == AgreementUsageUnit.Minutes ? EntitlementCalculator.Round(amount, roundingMinutes) : amount;

    private static string KeyOf(AgreementUsage usage)
        => EntitlementCalculator.KeyOf(usage.Unit, usage.Source, usage.EntryId, usage.SourceRef, usage.StartUtc);

    private static string KeyOf(AgreementUsageUnit unit, AgreementCountedUsage counted)
        => EntitlementCalculator.KeyOf(unit, counted.Source, counted.EntryId, counted.SourceRef, counted.StartUtc);

    private static AgreementCountedUsage RecordOf(string source, string entryId, string sourceRef, string userId, DateTime startUtc, decimal amount)
        => new()
        {
            Source = source,
            EntryId = entryId,
            SourceRef = sourceRef,
            UserId = userId,
            StartUtc = startUtc,
            Amount = amount,
        };

    private sealed class Entry
    {
        public AgreementUsageUnit Unit { get; init; }

        public string Source { get; init; }

        public string EntryId { get; init; }

        public string SourceRef { get; set; }

        public string UserId { get; set; }

        public DateTime StartUtc { get; set; }

        public int RoundingMinutes { get; set; }

        // What was counted before, what was seen of it now, what of that counts now, and what was counted for nothing.
        public decimal Counted { get; set; }

        public decimal Taken { get; set; }

        public decimal Given { get; set; }

        public decimal Spare { get; set; }
    }
}
