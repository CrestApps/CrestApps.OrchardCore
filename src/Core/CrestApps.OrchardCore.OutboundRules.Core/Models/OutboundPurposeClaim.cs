namespace CrestApps.OrchardCore.OutboundRules.Core.Models;

/// <summary>
/// What a record says its calls and texts are for.
/// </summary>
/// <param name="Purpose">The purpose, or <see langword="null"/> for marketing.</param>
/// <param name="SetBy">The user who said it is for something else than marketing.</param>
/// <param name="SetUtc">When they said so.</param>
public sealed record OutboundPurposeClaim(string Purpose, string SetBy, DateTime? SetUtc);
