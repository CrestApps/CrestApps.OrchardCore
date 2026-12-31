using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Orders.ViewModels;

/// <summary>
/// The cart page, for a buyer whose checkout wasn't started because too many were.
/// </summary>
public class CartCheckoutRefusedViewModel
{
    /// <summary>
    /// Gets or sets how many minutes to wait before trying again.
    /// </summary>
    public int MinutesToWait { get; set; }

    /// <summary>
    /// Gets or sets the content of the cart page.
    /// </summary>
    public IShape Cart { get; set; }
}
