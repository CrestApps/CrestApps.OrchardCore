namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

/// <summary>
/// A clock whose elapsed time only a test moves forward. Work takes no time on it, however slow the machine is, and can take
/// long without the test waiting for it. The date stays the system's.
/// </summary>
public sealed class ManualTimeProvider : TimeProvider
{
    private TimeSpan _offset;

    /// <summary>
    /// Moves the time forward.
    /// </summary>
    /// <param name="time">How far.</param>
    public void Advance(TimeSpan time)
        => _offset += time;

    /// <inheritdoc/>
    public override long GetTimestamp()
        => (long)(_offset.TotalSeconds * TimestampFrequency);
}
