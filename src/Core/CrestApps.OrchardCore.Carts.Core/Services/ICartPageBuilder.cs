using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Carts.Core.Services;

/// <summary>
/// Builds the cart page, for a module that answers a post from it with the page again, such as a checkout that wasn't
/// started. The Carts feature provides it.
/// </summary>
public interface ICartPageBuilder
{
    /// <summary>
    /// Builds the page's content, the <c>Cart</c> shape a theme can override, from the visitor's cart as it is now.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The shape.</returns>
    Task<IShape> BuildAsync(CancellationToken cancellationToken = default);
}
