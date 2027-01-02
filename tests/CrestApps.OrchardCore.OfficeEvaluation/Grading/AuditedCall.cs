namespace CrestApps.OrchardCore.OfficeEvaluation.Grading;

/// <summary>
/// A call of a tool as the site's audit trail has it.
/// </summary>
/// <param name="Tool">The name of the tool.</param>
/// <param name="Caller">The user name it ran as.</param>
/// <param name="Outcome">How it ended.</param>
public sealed record AuditedCall(string Tool, string Caller, string Outcome);
