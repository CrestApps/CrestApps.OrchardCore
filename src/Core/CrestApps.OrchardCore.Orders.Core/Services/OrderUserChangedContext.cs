using CrestApps.OrchardCore.Orders.Core.Models;

namespace CrestApps.OrchardCore.Orders.Core.Services;

/// <summary>
/// An order not checked out yet that staff gave to another customer.
/// </summary>
public sealed class OrderUserChangedContext
{
    /// <summary>
    /// Initializes a new instance of the <see cref="OrderUserChangedContext"/> class.
    /// </summary>
    /// <param name="order">The order, for its new customer.</param>
    /// <param name="previousUserId">The user it was for before, or <see langword="null"/>.</param>
    public OrderUserChangedContext(Order order, string previousUserId)
    {
        Order = order;
        PreviousUserId = previousUserId;
    }

    /// <summary>
    /// Gets the order. Its user is <see langword="null"/> when its new email is nobody's sign-in.
    /// </summary>
    public Order Order { get; }

    /// <summary>
    /// Gets the user it was for before, or <see langword="null"/>.
    /// </summary>
    public string PreviousUserId { get; }
}
