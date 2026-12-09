using CrestApps.Core.AI;
using CrestApps.OrchardCore.AgenticCommerce.AI;
using CrestApps.OrchardCore.AI.Core.Extensions;
using CrestApps.OrchardCore.Products.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AgenticCommerce;

/// <summary>
/// Registers <c>updateStoreCartLine</c> with the other storefront cart tools, when the Orchard Core AI Agent feature and
/// the product listing and feeds are on, and marks it safe for anonymous storefront visitors: like
/// <c>addToStoreCart</c>, it changes only the caller's own cart and never pays.
/// </summary>
[Feature(AgenticCommerceConstants.Features.AgenticCommerce)]
[RequireFeatures(AIFeatureIds.Agent, ProductConstants.Feature.Listing, ProductConstants.Feature.Feeds)]
public sealed class StoreCartLineAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="StoreCartLineAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public StoreCartLineAIToolsStartup(IStringLocalizer<StoreCartLineAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<UpdateStoreCartLineTool>(UpdateStoreCartLineTool.ToolName)
            .WithTitle(S["Update Store Cart Line"])
            .WithDescription(S["Changes how many of an item the buyer has in their own cart; 0 removes it. Returns the cart."])
            .WithCategory(S["Commerce"])
            .Selectable();

        services.MarkAIToolAnonymousSafe(UpdateStoreCartLineTool.ToolName);
    }
}
