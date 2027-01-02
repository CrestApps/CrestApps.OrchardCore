using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Testing;

/// <summary>
/// A clock a test moves forward, so what a site does weeks later is tested in seconds. It tells the real time until it is
/// moved. Give it to the host with <see cref="OrchardTestHostOptions.ConfigureOrchard"/>, and put it back after the test
/// when the site is shared.
/// </summary>
public sealed class TestClock : Clock, IClock
{
    private long _offsetTicks;

    /// <summary>
    /// Gets or sets how far the clock is ahead of the real time.
    /// </summary>
    public TimeSpan Offset
    {
        get => TimeSpan.FromTicks(Interlocked.Read(ref _offsetTicks));
        set => Interlocked.Exchange(ref _offsetTicks, value.Ticks);
    }

    DateTime IClock.UtcNow => DateTime.UtcNow + Offset;
}
