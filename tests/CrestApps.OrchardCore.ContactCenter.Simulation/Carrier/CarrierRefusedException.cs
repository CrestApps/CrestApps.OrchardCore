namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// The carrier answered that it won't do it. Nothing happened.
/// </summary>
/// <param name="message">What the carrier said.</param>
/// <param name="reason">Why.</param>
public sealed class CarrierRefusedException(string message, CarrierRefusal reason = CarrierRefusal.Other) : Exception(message)
{
    /// <summary>
    /// Gets why.
    /// </summary>
    public CarrierRefusal Reason { get; } = reason;
}
