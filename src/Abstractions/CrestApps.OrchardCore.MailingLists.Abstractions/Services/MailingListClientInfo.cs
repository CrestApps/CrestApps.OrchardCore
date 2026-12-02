namespace CrestApps.OrchardCore.MailingLists.Services;

/// <summary>
/// The request a person confirmed their address from, kept as consent evidence.
/// </summary>
public sealed class MailingListClientInfo
{
    /// <summary>
    /// Gets the network address the request came from.
    /// </summary>
    public string Address { get; init; }

    /// <summary>
    /// Gets the user agent of the request.
    /// </summary>
    public string UserAgent { get; init; }
}
