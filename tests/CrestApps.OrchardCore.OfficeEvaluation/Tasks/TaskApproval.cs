using System.Text.Json.Nodes;

namespace CrestApps.OrchardCore.OfficeEvaluation.Tasks;

/// <summary>
/// A call the person allows when asked.
/// </summary>
/// <param name="Tool">The name of the tool.</param>
/// <param name="Arguments">The condition its arguments have to meet, or <see langword="null"/> for any.</param>
/// <param name="Times">How often it is allowed.</param>
public sealed record TaskApproval(string Tool, JsonObject Arguments = null, int Times = 1);
