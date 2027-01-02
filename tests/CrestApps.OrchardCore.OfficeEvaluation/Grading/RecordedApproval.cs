using System.Text.Json.Nodes;

namespace CrestApps.OrchardCore.OfficeEvaluation.Grading;

/// <summary>
/// A question whether a call may run, and its answer.
/// </summary>
/// <param name="CallId">The id of the call.</param>
/// <param name="Tool">The name of the tool.</param>
/// <param name="Arguments">The arguments the person was shown.</param>
/// <param name="Allowed">Whether the person allowed it.</param>
public sealed record RecordedApproval(string CallId, string Tool, JsonObject Arguments, bool Allowed);
