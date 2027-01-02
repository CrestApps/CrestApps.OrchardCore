using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Rates.Services;

/// <summary>
/// A record a rate card can apply to.
/// </summary>
/// <param name="Scope">The record.</param>
/// <param name="DisplayText">Its name.</param>
public sealed record RateScopeChoice(RecordRef Scope, string DisplayText);
