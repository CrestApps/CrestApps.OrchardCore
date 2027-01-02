using CrestApps.OrchardCore.ContactCenter.Models;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// How the contact center of a run is set up.
/// </summary>
public sealed record CallSettings
{
    /// <summary>
    /// Gets the moment the run starts.
    /// </summary>
    public DateTimeOffset Start { get; init; } = new(2027, 2, 2, 17, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Gets how the campaign is dialed.
    /// </summary>
    public DialerMode Mode { get; init; } = DialerMode.Progressive;

    /// <summary>
    /// Gets how many calls are placed for one agent, where the mode places more than one.
    /// </summary>
    public int CallsPerAgent { get; init; } = 1;

    /// <summary>
    /// Gets a value indicating whether the carrier says who answered.
    /// </summary>
    public bool DetectsMachines { get; init; }

    /// <summary>
    /// Gets how many times a person is called who was not reached.
    /// </summary>
    public int MaxAttempts { get; init; } = 1;

    /// <summary>
    /// Gets a value indicating whether the campaign sells something. It tells something otherwise, which needs no consent.
    /// </summary>
    public bool Sells { get; init; }

    /// <summary>
    /// Gets how the application reaches the carrier.
    /// </summary>
    public CarrierKind Carrier { get; init; }

    /// <summary>
    /// Creates what the application sees of the carrier.
    /// </summary>
    /// <returns>A new one, for one site.</returns>
    public ICarrierFace CreateFace()
        => Carrier switch
        {
            CarrierKind.Telnyx => new TelnyxFace(),
            _ => new ContractFace(),
        };
}
