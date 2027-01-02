namespace CrestApps.OrchardCore.OutboundRules.Reference;

/// <summary>
/// An earlier attempt to sell something to the person.
/// </summary>
/// <param name="AtUtc">When.</param>
/// <param name="Subject">What about.</param>
/// <param name="IsText">Whether it was a text.</param>
public sealed record EarlierContact(DateTime AtUtc, string Subject, bool IsText);
