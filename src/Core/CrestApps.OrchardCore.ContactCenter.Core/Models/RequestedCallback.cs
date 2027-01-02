namespace CrestApps.OrchardCore.ContactCenter.Core.Models;

/// <summary>
/// Keeps on a callback's activity that the person asked for the call, and when, which is what allows it.
/// </summary>
public sealed class RequestedCallback
{
    /// <summary>
    /// Gets or sets when the person asked.
    /// </summary>
    public DateTime RequestedUtc { get; set; }

    /// <summary>
    /// Gets or sets the number they asked to be called on.
    /// </summary>
    public string Number { get; set; }

    /// <summary>
    /// Gets or sets where they asked, such as the id of the call they were on.
    /// </summary>
    public string AskedIn { get; set; }

    /// <summary>
    /// Gets or sets the id of the callback request.
    /// </summary>
    public string CallbackRequestId { get; set; }
}
