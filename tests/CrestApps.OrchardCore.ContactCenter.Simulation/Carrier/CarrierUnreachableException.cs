namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// No answer came. The request may have taken effect.
/// </summary>
/// <param name="message">What went wrong.</param>
public sealed class CarrierUnreachableException(string message) : Exception(message);
