namespace CrestApps.OrchardCore.AI.Core.Models;

/// <summary>
/// What a QA cohort still has to do behind its cursor, so each conversation is scored once however late it closes.
/// </summary>
public sealed class AIQACohortProgress
{
    /// <summary>
    /// Gets or sets the profiles whose open conversations behind the cursor are already in <see cref="Pending"/>.
    /// </summary>
    public List<string> ProfileIds { get; set; } = [];

    /// <summary>
    /// Gets or sets the conversations already looked at whose last activity falls in the second of the cursor, so others of
    /// the same second are not missed.
    /// </summary>
    public List<string> CursorSessionIds { get; set; } = [];

    /// <summary>
    /// Gets or sets the sampled conversations behind the cursor that are still open, or could not be scored yet.
    /// </summary>
    public List<AIQACohortPendingSession> Pending { get; set; } = [];
}
