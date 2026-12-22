using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Agreements.Models;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// The recurring lines an agreement had on each day. An amendment changes the agreement when it is saved, but takes effect
/// on its own day, before or after: each change is put in from that day on, and a change that isn't in effect yet is left
/// out. Pure.
/// </summary>
internal sealed class AgreementTermsTimeline
{
    private static readonly JsonSerializerOptions _json = new() { Converters = { new JsonStringEnumConverter() } };

    private readonly List<(DateOnly From, IReadOnlyList<AgreementAddition> Additions)> _terms;

    private AgreementTermsTimeline(List<(DateOnly From, IReadOnlyList<AgreementAddition> Additions)> terms)
    {
        _terms = terms;
    }

    /// <summary>
    /// Gets the days the recurring lines changed.
    /// </summary>
    public IEnumerable<DateOnly> Changes
        => _terms.Skip(1).Select(term => term.From);

    /// <summary>
    /// Gets the id of every recurring line the agreement has had.
    /// </summary>
    public IEnumerable<string> AdditionIds
        => _terms.SelectMany(term => term.Additions).Select(addition => addition.Id).Distinct(StringComparer.Ordinal);

    /// <summary>
    /// Gets every form each recurring line has had.
    /// </summary>
    /// <param name="additionId">The line.</param>
    /// <returns>The forms.</returns>
    public IEnumerable<AgreementAddition> FormsOf(string additionId)
        => _terms.SelectMany(term => term.Additions).Where(addition => string.Equals(addition.Id, additionId, StringComparison.Ordinal));

    /// <summary>
    /// Builds the timeline of an agreement.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="amendments">Its amendments, in any order.</param>
    /// <param name="today">The day; amendments that take effect later are left out.</param>
    /// <returns>The timeline.</returns>
    public static AgreementTermsTimeline Of(Agreement agreement, IEnumerable<AgreementAmendment> amendments, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(agreement);

        var changes = (amendments ?? [])
            .OrderBy(amendment => amendment.Sequence)
            .Select(amendment => (amendment.EffectiveDate, Before: LinesOf(amendment.Before), After: LinesOf(amendment.After)))
            .Where(change => !Same(change.Before, change.After))
            .ToList();
        IReadOnlyList<AgreementAddition> current = [.. (agreement.Additions ?? []).Where(addition => !string.IsNullOrEmpty(addition.Id))];

        if (changes.Count == 0)
        {
            return new AgreementTermsTimeline([(DateOnly.MinValue, current)]);
        }

        var first = changes[0].Before;
        var days = changes.Select(change => change.EffectiveDate).Where(day => day <= today).Distinct().Order().ToList();
        var terms = new List<(DateOnly From, IReadOnlyList<AgreementAddition> Additions)> { (DateOnly.MinValue, Read(first)) };

        foreach (var day in days)
        {
            var lines = first.ToDictionary(pair => pair.Key, pair => pair.Value.DeepClone().AsObject(), StringComparer.Ordinal);

            foreach (var (_, before, after) in changes.Where(change => change.EffectiveDate <= day))
            {
                Apply(lines, before, after);
            }

            terms.Add((day, Read(lines)));
        }

        // Once every change is in effect, the agreement itself says it best.
        if (changes.TrueForAll(change => change.EffectiveDate <= today))
        {
            terms[^1] = (terms[^1].From, current);
        }

        return new AgreementTermsTimeline(terms);
    }

    /// <summary>
    /// Gives a recurring line as it was on a day.
    /// </summary>
    /// <param name="additionId">The line.</param>
    /// <param name="day">The day.</param>
    /// <returns>The line, or <see langword="null"/> when the agreement didn't have it.</returns>
    public AgreementAddition On(string additionId, DateOnly day)
        => _terms.FindLast(term => term.From <= day).Additions?.FirstOrDefault(addition => string.Equals(addition.Id, additionId, StringComparison.Ordinal));

    /// <summary>
    /// Gives a recurring line as it last was with a frequency and timing it had before a day, or else as it first was.
    /// </summary>
    /// <param name="additionId">The line.</param>
    /// <param name="frequency">The frequency.</param>
    /// <param name="timing">The timing.</param>
    /// <param name="day">The day.</param>
    /// <returns>The line, or <see langword="null"/> when it never had them.</returns>
    public AgreementAddition LastFormOf(string additionId, AdditionFrequency frequency, AdditionTiming timing, DateOnly day)
    {
        return Forms(_terms.Where(term => term.From <= day)).LastOrDefault() ?? Forms(_terms).FirstOrDefault();

        IEnumerable<AgreementAddition> Forms(IEnumerable<(DateOnly From, IReadOnlyList<AgreementAddition> Additions)> terms)
            => terms.SelectMany(term => term.Additions).Where(addition => string.Equals(addition.Id, additionId, StringComparison.Ordinal) && addition.Frequency == frequency && addition.Timing == timing);
    }

    private static Dictionary<string, JsonObject> LinesOf(string terms)
    {
        var lines = new Dictionary<string, JsonObject>(StringComparer.Ordinal);

        if (string.IsNullOrEmpty(terms) || JsonNode.Parse(terms)?[nameof(Agreement.Additions)] is not JsonArray additions)
        {
            return lines;
        }

        foreach (var addition in additions.OfType<JsonObject>())
        {
            if (addition[nameof(AgreementAddition.Id)]?.GetValue<string>() is { Length: > 0 } id)
            {
                lines[id] = addition;
            }
        }

        return lines;
    }

    // Only what the change itself changed, so a change that takes effect later doesn't come along with an earlier one.
    private static void Apply(Dictionary<string, JsonObject> lines, Dictionary<string, JsonObject> before, Dictionary<string, JsonObject> after)
    {
        foreach (var id in before.Keys.Where(id => !after.ContainsKey(id)))
        {
            lines.Remove(id);
        }

        foreach (var (id, line) in after)
        {
            if (!before.TryGetValue(id, out var was) || !lines.TryGetValue(id, out var kept))
            {
                lines[id] = line.DeepClone().AsObject();

                continue;
            }

            foreach (var name in line.Select(pair => pair.Key).Union(was.Select(pair => pair.Key)).Where(name => !JsonNode.DeepEquals(line[name], was[name])).ToList())
            {
                kept[name] = line[name]?.DeepClone();
            }
        }
    }

    private static bool Same(Dictionary<string, JsonObject> before, Dictionary<string, JsonObject> after)
        => before.Count == after.Count && before.All(pair => after.TryGetValue(pair.Key, out var line) && JsonNode.DeepEquals(pair.Value, line));

    private static List<AgreementAddition> Read(Dictionary<string, JsonObject> lines)
        => [.. lines.Values.Select(line => line.Deserialize<AgreementAddition>(_json))];
}
