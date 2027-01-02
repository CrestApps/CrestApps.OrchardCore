namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// Of a hundred or more calls people answered in thirty days, no more were abandoned than the campaign allows. Counted from
/// what the carrier saw, not from what the application noted.
/// </summary>
public sealed class FewCallsAreAbandoned : ICallInvariant
{
    private const int _fewestAnswers = 100;
    private static readonly TimeSpan _window = TimeSpan.FromDays(30);

    /// <inheritdoc/>
    public string Id => "I10";

    /// <inheritdoc/>
    public IEnumerable<string> Check(WorldView view)
    {
        ArgumentNullException.ThrowIfNull(view);

        if (!view.HasEnded || !view.IsPaced || view.MaximumAbandonedPercent <= 0)
        {
            yield break;
        }

        var answered = view.Legs
            .Where(leg => leg is { Kind: LegKind.Customer, AnsweredUtc: not null, IsUnheard: false } &&
                leg.Plan.Answer == CustomerAnswer.Person &&
                leg.AnsweredUtc > view.NowUtc - _window)
            .ToArray();

        if (answered.Length < _fewestAnswers)
        {
            yield break;
        }

        var abandoned = answered.Count(leg => NobodyIsLeftAlone.IsLeftAlone(leg, view.NowUtc));
        var percent = 100d * abandoned / answered.Length;

        if (percent > view.MaximumAbandonedPercent)
        {
            yield return $"Of {answered.Length} answered calls {abandoned} were abandoned, which is more than {view.MaximumAbandonedPercent} in a hundred.";
        }
    }
}
