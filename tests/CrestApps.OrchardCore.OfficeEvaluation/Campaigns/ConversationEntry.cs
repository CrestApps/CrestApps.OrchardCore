namespace CrestApps.OrchardCore.OfficeEvaluation.Campaigns;

/// <summary>
/// Something that was said during a run.
/// </summary>
/// <param name="Speaker">Who said it: <c>person</c> or <c>assistant</c>.</param>
/// <param name="Text">The text.</param>
public sealed record ConversationEntry(string Speaker, string Text)
{
    /// <summary>
    /// The speaker who asks.
    /// </summary>
    public const string Person = "person";

    /// <summary>
    /// The speaker who does the work.
    /// </summary>
    public const string Assistant = "assistant";
}
