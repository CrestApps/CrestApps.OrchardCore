using System.Text.Json.Nodes;

namespace CrestApps.OrchardCore.Testing.Simulation;

/// <summary>
/// What a <see cref="ScriptedModel"/> answers: text, or a call of one of the tools or agents it was offered.
/// </summary>
/// <param name="Text">The text, or <see langword="null"/> for a tool call.</param>
/// <param name="ToolName">The tool or agent to call, or <see langword="null"/> for text.</param>
/// <param name="Arguments">The arguments of the call.</param>
/// <param name="StatusCode">The HTTP status to fail with instead, or <see langword="null"/> to answer.</param>
/// <param name="RetryAfter">The seconds after which the caller may ask again, or <see langword="null"/> to say nothing about it.</param>
/// <param name="Model">The model that answers, or <see langword="null"/> for <see cref="ScriptedModel.AnswersAs"/>.</param>
public sealed record ScriptedAnswer(string Text, string ToolName = null, JsonObject Arguments = null, int? StatusCode = null, int? RetryAfter = null, string Model = null);
