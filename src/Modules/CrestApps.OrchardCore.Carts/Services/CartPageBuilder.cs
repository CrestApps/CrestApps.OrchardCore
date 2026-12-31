using CrestApps.OrchardCore.Carts.Core;
using CrestApps.OrchardCore.Carts.Core.Services;
using CrestApps.OrchardCore.Carts.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Carts.Services;

/// <summary>
/// Builds the cart page's content: the priced cart, its checkout and what else can be done with it.
/// </summary>
internal sealed class CartPageBuilder : ICartPageBuilder
{
    private readonly ICartService _cartService;
    private readonly IEnumerable<ICartActionProvider> _actionProviders;
    private readonly IShapeFactory _shapeFactory;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly LinkGenerator _linkGenerator;

    public CartPageBuilder(
        ICartService cartService,
        IEnumerable<ICartActionProvider> actionProviders,
        IShapeFactory shapeFactory,
        IHttpContextAccessor httpContextAccessor,
        LinkGenerator linkGenerator)
    {
        _cartService = cartService;
        _actionProviders = actionProviders;
        _shapeFactory = shapeFactory;
        _httpContextAccessor = httpContextAccessor;
        _linkGenerator = linkGenerator;
    }

    /// <inheritdoc/>
    public async Task<IShape> BuildAsync(CancellationToken cancellationToken = default)
    {
        var cart = await _cartService.GetCurrentAsync(cancellationToken);
        var pricing = await _cartService.PriceAsync(cart, cancellationToken);
        var actions = new List<CartAction>();

        foreach (var provider in _actionProviders)
        {
            actions.AddRange(await provider.GetActionsAsync(pricing, cancellationToken));
        }

        return await _shapeFactory.CreateAsync<CartViewModel>("Cart", model =>
        {
            model.Pricing = pricing;
            model.CheckoutUrl = _linkGenerator.GetPathByRouteValues(_httpContextAccessor.HttpContext, CartConstants.RouteNames.Checkout, values: null);
            model.Actions = actions;
        });
    }
}
