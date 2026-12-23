using CrestApps.Core.Models;
using CrestApps.OrchardCore.FollowUps.Models;

namespace CrestApps.OrchardCore.FollowUps.Core.Models;

/// <summary>
/// A pause, resume or cancellation someone asked for, saved with the caller's own changes and applied to the follow-up
/// right after. The follow-up itself is also saved by the queue, so changing it in the caller's session could fail the
/// caller's save; adding this record can't.
/// </summary>
public sealed class FollowUpRequestedChange : CatalogItem
{
    /// <summary>
    /// Gets or sets the id of the follow-up to change.
    /// </summary>
    public string FollowUpId { get; set; }

    /// <summary>
    /// Gets or sets what was asked for: <see cref="FollowUpChangeKind.Paused"/>, <see cref="FollowUpChangeKind.Resumed"/>
    /// or <see cref="FollowUpChangeKind.Canceled"/>.
    /// </summary>
    public FollowUpChangeKind Kind { get; set; }

    /// <summary>
    /// Gets or sets whether the personal data the follow-up keeps is removed with it, for a request to erase a person's data.
    /// </summary>
    public bool ErasesPersonalData { get; set; }

    /// <summary>
    /// Gets or sets why, when someone said.
    /// </summary>
    public string Reason { get; set; }

    /// <summary>
    /// Gets or sets the id of the user who asked, or <see langword="null"/> when code did.
    /// </summary>
    public string Actor { get; set; }

    /// <summary>
    /// Gets or sets when it was asked for, in UTC.
    /// </summary>
    public DateTime RequestedUtc { get; set; }
}
