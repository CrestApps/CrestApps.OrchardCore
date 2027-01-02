using CrestApps.OrchardCore.Testing.Simulation;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Testing;

/// <summary>
/// Shows the virtual clock of a simulation as Orchard Core's clock. Services that take <see cref="IClock"/> and services
/// that take <see cref="TimeProvider"/> then see the same moment.
/// </summary>
public sealed class SimulationClock : IClock
{
    private readonly Clock _timeZones = new();
    private readonly VirtualClock _clock;
    private readonly TimeSpan _offset;

    /// <summary>
    /// Initializes a new instance of the <see cref="SimulationClock"/> class.
    /// </summary>
    /// <param name="clock">The clock of the simulation.</param>
    /// <param name="offset">How far the clock of this server is off, for a run with several servers.</param>
    public SimulationClock(VirtualClock clock, TimeSpan offset = default)
    {
        ArgumentNullException.ThrowIfNull(clock);

        _clock = clock;
        _offset = offset;
    }

    /// <inheritdoc/>
    public DateTime UtcNow => (_clock.GetUtcNow() + _offset).UtcDateTime;

    /// <inheritdoc/>
    public ITimeZone[] GetTimeZones()
        => _timeZones.GetTimeZones();

    /// <inheritdoc/>
    public ITimeZone GetTimeZone(string timeZoneId)
        => _timeZones.GetTimeZone(timeZoneId);

    /// <inheritdoc/>
    public ITimeZone GetSystemTimeZone()
        => _timeZones.GetTimeZone("UTC");

    /// <inheritdoc/>
    public DateTimeOffset ConvertToTimeZone(DateTimeOffset dateTimeOffset, ITimeZone timeZone)
        => _timeZones.ConvertToTimeZone(dateTimeOffset, timeZone);
}
