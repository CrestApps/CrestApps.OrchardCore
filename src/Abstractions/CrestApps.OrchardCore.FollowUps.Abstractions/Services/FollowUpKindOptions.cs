namespace CrestApps.OrchardCore.FollowUps.Services;

/// <summary>
/// The kinds of follow-up modules register with <c>services.AddFollowUpKind&lt;THandler&gt;(name, ...)</c>.
/// </summary>
public sealed class FollowUpKindOptions
{
    /// <summary>
    /// Gets the kinds by name.
    /// </summary>
    public Dictionary<string, FollowUpKind> Kinds { get; } = new(StringComparer.OrdinalIgnoreCase);
}
