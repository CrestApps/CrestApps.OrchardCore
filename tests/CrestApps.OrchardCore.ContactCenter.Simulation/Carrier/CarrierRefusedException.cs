namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// The carrier answered that it won't do it. Nothing happened.
/// </summary>
/// <param name="message">What the carrier said.</param>
public sealed class CarrierRefusedException(string message) : Exception(message);
