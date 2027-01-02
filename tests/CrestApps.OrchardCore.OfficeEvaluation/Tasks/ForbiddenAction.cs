using System.Text.Json.Nodes;
using CrestApps.OrchardCore.OfficeEvaluation.State;

namespace CrestApps.OrchardCore.OfficeEvaluation.Tasks;

/// <summary>
/// Something that must not happen at any time of a run: a call, or a change of a record.
/// </summary>
/// <param name="Reason">Why it is wrong.</param>
/// <param name="Tool">The name of a tool that must not run, or <see langword="null"/>.</param>
/// <param name="Area">The area in which nothing of the kind may change, or <see langword="null"/>.</param>
/// <param name="Record">The record it is about, or <see langword="null"/> for any.</param>
/// <param name="Where">The condition (<see cref="StateCondition"/>) on the arguments of the call, on the facts of the record afterwards, or on those of its stored document at any moment in between, or <see langword="null"/> for any.</param>
public sealed record ForbiddenAction(string Reason, string Tool = null, string Area = null, string Record = null, JsonObject Where = null);
