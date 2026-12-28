namespace CrestApps.OrchardCore.AI.Core.Models;

/// <summary>
/// A conversation a QA cohort looked at and has still to score.
/// </summary>
public sealed class AIQACohortPendingSession
{
    /// <summary>
    /// Gets or sets the conversation.
    /// </summary>
    public string SessionId { get; set; }

    /// <summary>
    /// Gets or sets how many times scoring it failed; 0 for a conversation that was still open.
    /// </summary>
    public int Attempts { get; set; }

    /// <summary>
    /// Gets or sets when it is tried again after a failure, or <see langword="null"/> for the next pass.
    /// </summary>
    public DateTime? NotBeforeUtc { get; set; }
}
