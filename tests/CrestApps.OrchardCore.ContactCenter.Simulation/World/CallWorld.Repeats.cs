namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// Sends every message of the carrier a second time when the run is over: a carrier may, and it must change nothing.
/// </summary>
public sealed partial class CallWorld
{
    /// <summary>
    /// The id of the rule that a repeated message changes nothing.
    /// </summary>
    public const string RepeatsRuleId = "I11";

    /// <summary>
    /// Gets or sets a value indicating whether every message is sent again after the run.
    /// </summary>
    public bool RepeatsMessages { get; set; } = true;

    private async Task RepeatMessagesAsync(CancellationToken cancellationToken)
    {
        var before = await _site.ReadDocumentsAsync(cancellationToken);

        if (before.Count == 0)
        {
            throw new InvalidOperationException("The store of the site could not be read, so nothing can be compared.");
        }

        var legs = Carrier.Legs.Count;
        var broken = _broken.Count;

        foreach (var notice in _delivered.Values.ToArray())
        {
            await FinishAsync(DeliverAsync(notice, cancellationToken), cancellationToken);
            await FinishAsync(_deadlines.WhenIdleAsync(), cancellationToken);

            var after = await _site.ReadDocumentsAsync(cancellationToken);

            foreach (var difference in Compare(before, after))
            {
                Break(RepeatsRuleId, $"{notice.Id} ({notice.Leg.Id} {notice.State}) came twice: {difference}");
            }

            if (Carrier.Legs.Count > legs)
            {
                Break(RepeatsRuleId, $"{notice.Id} ({notice.Leg.Id} {notice.State}) came twice and placed a call.");
            }

            if (_broken.Count > broken)
            {
                break;
            }
        }
    }

    private static IEnumerable<string> Compare(IReadOnlyDictionary<string, string> before, IReadOnlyDictionary<string, string> after)
    {
        foreach (var (key, content) in after)
        {
            if (!before.TryGetValue(key, out var old))
            {
                yield return $"{key} is new: {content}";
            }
            else if (!string.Equals(old, content, StringComparison.Ordinal))
            {
                var at = old.Zip(content).TakeWhile(pair => pair.First == pair.Second).Count();
                var from = Math.Max(0, at - 60);
                yield return $"{key} changed from ...{Cut(old, from)}... to ...{Cut(content, from)}...";
            }
        }

        foreach (var key in before.Keys.Except(after.Keys, StringComparer.Ordinal))
        {
            yield return $"{key} is gone.";
        }
    }

    private static string Cut(string text, int from)
        => text.Substring(from, Math.Min(160, text.Length - from));
}
