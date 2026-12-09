using CrestApps.Core.AI;
using CrestApps.OrchardCore.Checkout.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Checkout;

/// <summary>
/// Registers the signed-in buyer's own saved card tools whenever the Checkout and AI features are on. Like the payment
/// methods page of the account, they need only a signed-in buyer and work on that buyer's own cards: the cards the
/// checkout kept for automatic payments, and those a provider such as Stripe keeps in its wallet. Changing a card asks for
/// approval, because it changes which card is charged.
/// </summary>
[Feature(CheckoutConstants.Features.Area)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class MyPaymentMethodsAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MyPaymentMethodsAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public MyPaymentMethodsAIToolsStartup(IStringLocalizer<MyPaymentMethodsAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListMyPaymentMethodsTool>(ListMyPaymentMethodsTool.TheName)
            .WithTitle(S["List My Payment Methods"])
            .WithDescription(S["Lists the signed-in customer's saved cards: brand, last 4 digits, expiry, and which one is the default for automatic payments. A card's full number is never shown."])
            .WithCategory(S["My Account"])
            .Selectable();

        services.AddCoreAITool<UpdateMyPaymentMethodTool>(UpdateMyPaymentMethodTool.TheName)
            .WithTitle(S["Update My Payment Method"])
            .WithDescription(S["Makes one of the signed-in customer's kept cards the default for automatic payments, or removes one of their saved cards."])
            .WithCategory(S["My Account"])
            .AsWrite()
            .RequireApproval()
            .Selectable();
    }
}
