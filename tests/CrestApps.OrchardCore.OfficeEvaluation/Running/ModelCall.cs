namespace CrestApps.OrchardCore.OfficeEvaluation.Running;

/// <summary>
/// A call of the model, as the site metered it.
/// </summary>
/// <param name="Model">The model that answered, as the provider named it.</param>
/// <param name="InputTokens">The input tokens, the cached ones included.</param>
/// <param name="CachedInputTokens">The input tokens the provider took from its cache.</param>
/// <param name="OutputTokens">The output tokens.</param>
/// <param name="Milliseconds">How long the answer took.</param>
public sealed record ModelCall(string Model, long InputTokens, long CachedInputTokens, long OutputTokens, double Milliseconds);
