namespace CrestApps.OrchardCore.Bookings.ViewModels;

/// <summary>
/// The page a person without scripts gets when they asked for places on waitlists too often.
/// </summary>
public class BookingWaitlistRefusedViewModel
{
    /// <summary>
    /// Gets or sets what happened and when to try again.
    /// </summary>
    public string Message { get; set; }

    /// <summary>
    /// Gets or sets the page of the site they came from.
    /// </summary>
    public string ReturnUrl { get; set; }
}
