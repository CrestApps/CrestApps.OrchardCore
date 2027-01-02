using System.Text.Json.Nodes;

namespace CrestApps.OrchardCore.OfficeEvaluation.Tasks;

/// <summary>
/// One call of a scripted solution.
/// </summary>
/// <param name="Tool">The name of the tool.</param>
/// <param name="Arguments">Its arguments. A text in <c>${kept:name}</c> stands for what an earlier step kept.</param>
/// <param name="Keep">What to keep of the result, by name: where it is, such as <c>returns[0].id</c>.</param>
/// <param name="Fails">Whether the site has to refuse it. A call that is refused where this is <see langword="false"/>, or runs where it is <see langword="true"/>, is a mistake in the solution.</param>
/// <param name="Says">What the result has to contain, for a tool that answers with a sentence when it did its work.</param>
public sealed record ScriptedStep(string Tool, JsonObject Arguments = null, IReadOnlyDictionary<string, string> Keep = null, bool Fails = false, string Says = null);
