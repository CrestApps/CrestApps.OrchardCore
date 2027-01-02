namespace CrestApps.OrchardCore.Telephony;

/// <summary>
/// A telephony provider whose settings name a number that plays back what it hears, for the soft phone's audio test.
/// </summary>
public interface IAudioTestProvider
{
    /// <summary>
    /// Gets the number or address the audio test calls, or <see langword="null"/> when the settings name none.
    /// </summary>
    /// <param name="cancellationToken">A token to monitor for cancellation requests.</param>
    ValueTask<string> GetAudioTestDestinationAsync(CancellationToken cancellationToken = default);
}
