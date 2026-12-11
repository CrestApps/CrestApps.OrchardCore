using CrestApps.Core.AI;
using CrestApps.OrchardCore.Carts.AI;
using CrestApps.OrchardCore.Carts.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Carts;

/// <summary>
/// Registers the signed-in shopper's own wishlist tools whenever the Wishlists and AI features are on. Like the Wishlist
/// page of the account, they need only a signed-in shopper and work on that shopper's own wishlist.
/// </summary>
[Feature(CartConstants.Features.Wishlists)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class WishlistAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="WishlistAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public WishlistAIToolsStartup(IStringLocalizer<WishlistAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListMyWishlistTool>(ListMyWishlistTool.TheName)
            .WithTitle(S["List My Wishlist"])
            .WithDescription(S["Lists the products the signed-in shopper saved to their wishlist, newest first, with their price and stock."])
            .WithCategory(S["My Orders"])
            .Selectable();

        services.AddCoreAITool<UpdateMyWishlistTool>(UpdateMyWishlistTool.TheName)
            .WithTitle(S["Update My Wishlist"])
            .WithDescription(S["Saves a product to the signed-in shopper's wishlist, or takes one off it. Only a product for sale can be saved."])
            .WithCategory(S["My Orders"])
            .Selectable();
    }
}
