namespace CrestApps.OrchardCore.Consent.Core.Services;

/// <summary>
/// Names an observer of consent changes, so that work can be queued for it without creating it.
/// </summary>
/// <param name="Name">The full name of the observer's type.</param>
public sealed record ConsentChangeObserverDescriptor(string Name);
