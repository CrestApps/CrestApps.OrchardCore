using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI;
using CrestApps.OrchardCore.Shipping.AI;
using CrestApps.OrchardCore.Shipping.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Shipping;

/// <summary>
/// Registers <c>setProductShippingDetails</c> when the Shipping and AI features are on: a product's weight, size and
/// shipping class, and those of its variants, with the Shipping card's rules. It needs <c>EditContent</c> on the product
/// and publishes the change unless asked to save a draft. The generic content tool no longer changes the Shipping part, so its
/// rules can't be skipped.
/// </summary>
[Feature(ShippingConstants.Features.Shipping)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class ProductShippingAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProductShippingAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ProductShippingAIToolsStartup(IStringLocalizer<ProductShippingAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<SetProductShippingDetailsTool>(SetProductShippingDetailsTool.TheName)
            .WithTitle(S["Set Product Shipping Details"])
            .WithDescription(S["Sets a product's weight, size (length, width and height) and shipping class, and the weight and size of variants that weigh or measure differently, with the Shipping card's checks. Fields left out keep their values. Publishes the change unless asked to save a draft; shipping rates use the published product."])
            .WithCategory(S["Shipping"])
            .Selectable();

        services.AddAIContentPartGuard(
            nameof(ShippingPart),
            "the product's Shipping card checks the weight and size ranges, the store's shipping classes and the product's variants",
            SetProductShippingDetailsTool.TheName);
    }
}
