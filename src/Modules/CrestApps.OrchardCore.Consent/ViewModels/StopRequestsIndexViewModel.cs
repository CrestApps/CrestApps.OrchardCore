using CrestApps.OrchardCore.Consent.StopRequests;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.Consent.ViewModels;

/// <summary>
/// The page that lists the messages that may be a request to stop.
/// </summary>
public class StopRequestsIndexViewModel
{
    /// <summary>
    /// Gets or sets which messages are listed.
    /// </summary>
    public StopRequestState State { get; set; }

    /// <summary>
    /// Gets or sets the list.
    /// </summary>
    public AdminListContext<StopRequest> List { get; set; }
}
