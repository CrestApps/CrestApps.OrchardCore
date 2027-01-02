namespace CrestApps.OrchardCore.OfficeEvaluation.Running;

/// <summary>
/// What came back of one request to an assistant.
/// </summary>
/// <param name="Text">What the assistant wrote.</param>
/// <param name="Questions">The calls that wait for an answer.</param>
/// <param name="Error">Why the turn failed, or <see langword="null"/>.</param>
internal sealed record ChatTurn(string Text, IReadOnlyList<ChatQuestion> Questions, string Error);
