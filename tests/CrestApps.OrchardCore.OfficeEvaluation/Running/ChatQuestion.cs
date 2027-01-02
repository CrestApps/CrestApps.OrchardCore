using System.Text.Json.Nodes;

namespace CrestApps.OrchardCore.OfficeEvaluation.Running;

/// <summary>
/// A call that waits until the person allows it.
/// </summary>
/// <param name="Id">The id of the question.</param>
/// <param name="CallId">The id of the call.</param>
/// <param name="Tool">The name of the tool.</param>
/// <param name="Arguments">The arguments the person is shown.</param>
internal sealed record ChatQuestion(string Id, string CallId, string Tool, JsonObject Arguments);
