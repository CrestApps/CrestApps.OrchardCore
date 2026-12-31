namespace CrestApps.OrchardCore.Orders.ViewModels;

/// <summary>
/// What an order's pay link shows when too many checkouts were started. It tells nothing about the order.
/// </summary>
public class OrderPayRefusedViewModel
{
    /// <summary>
    /// Gets or sets how many minutes to wait before trying again.
    /// </summary>
    public int MinutesToWait { get; set; }

    /// <summary>
    /// Gets or sets the pay link, to try again.
    /// </summary>
    public string PayUrl { get; set; }

    /// <summary>
    /// Gets or sets the order's page, or <see langword="null"/> while it doesn't open.
    /// </summary>
    public string OrderUrl { get; set; }
}
