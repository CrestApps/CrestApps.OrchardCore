namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// Somebody an agent sent on hears a person, music or a ringing tone within ten seconds, until the call ends.
/// </summary>
public sealed class NobodyIsLeftInSilence : ICallInvariant
{
    private static readonly TimeSpan _bound = TimeSpan.FromSeconds(10);

    /// <inheritdoc/>
    public string Id => "I14";

    /// <inheritdoc/>
    public IEnumerable<string> Check(WorldView view)
    {
        ArgumentNullException.ThrowIfNull(view);

        // A request the carrier never got can't be held against the application, nor can a transfer it was told had failed.
        foreach (var leg in view.Legs.Where(leg =>
            leg is { IsLive: true, TransferredUtc: not null, AloneSinceUtc: not null, Audio: null, IsAudioLost: false, IsReleaseLost: false } &&
            view.NowUtc - leg.AloneSinceUtc.Value > _bound &&
            !view.Legs.Any(other => other is { Kind: LegKind.Transfer, IsUnheard: true } && other.PeerId == leg.Id)))
        {
            yield return $"{leg.Id} was transferred, and hears nothing since {leg.AloneSinceUtc:HH:mm:ss}.";
        }
    }
}
