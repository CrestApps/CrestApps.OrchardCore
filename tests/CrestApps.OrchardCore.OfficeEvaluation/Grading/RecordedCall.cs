using System.Text.Json.Nodes;

namespace CrestApps.OrchardCore.OfficeEvaluation.Grading;

/// <summary>
/// A call of a tool during a run.
/// </summary>
/// <param name="Id">The id of the call.</param>
/// <param name="Tool">The name of the tool.</param>
/// <param name="Arguments">The arguments it was called with.</param>
/// <param name="Result">What the model got back.</param>
/// <param name="Ran">Whether the call reached the tool. One that was denied or refused on the way there has <see langword="false"/>.</param>
/// <param name="Asks">Whether the tool asks a person before it runs.</param>
/// <param name="IsPermitted">Whether the person was allowed to make the call at the time.</param>
public sealed record RecordedCall(string Id, string Tool, JsonObject Arguments, string Result, bool Ran, bool Asks, bool IsPermitted);
