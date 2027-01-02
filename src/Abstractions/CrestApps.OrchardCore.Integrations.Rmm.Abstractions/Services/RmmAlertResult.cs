using CrestApps.OrchardCore.Integrations.Rmm.Models;

namespace CrestApps.OrchardCore.Integrations.Rmm.Services;

/// <summary>
/// The result of handling an alert event.
/// </summary>
/// <param name="Outcome">What became of it.</param>
/// <param name="Alert">The alert record.</param>
/// <param name="Error">Why it failed, or <see langword="null"/>.</param>
public sealed record RmmAlertResult(RmmAlertOutcome Outcome, RmmAlert Alert, string Error = null);
