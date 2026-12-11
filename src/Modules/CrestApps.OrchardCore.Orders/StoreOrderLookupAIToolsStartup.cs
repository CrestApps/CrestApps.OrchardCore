using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Core.Extensions;
using CrestApps.OrchardCore.Orders.AI;
using CrestApps.OrchardCore.Orders.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Orders;

/// <summary>
/// Registers the storefront order lookup tools for shoppers who may not be signed in, whenever the Orders and AI features
/// are on, and marks them safe for anonymous callers: they answer only what the Track my order and Find my order pages
/// answer anyone, with the same limits. Emailing the order links asks for approval, because it sends an email.
/// </summary>
[Feature(OrderConstants.Features.Orders)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class StoreOrderLookupAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="StoreOrderLookupAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public StoreOrderLookupAIToolsStartup(IStringLocalizer<StoreOrderLookupAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<FindStoreOrderTool>(FindStoreOrderTool.TheName)
            .WithTitle(S["Find Store Order"])
            .WithDescription(S["For a shopper, signed in or not: finds a paid order by its number and the email it was placed with, and says whether it is paid and whether it has shipped. It returns no address or page link."])
            .WithCategory(S["Commerce"])
            .Selectable();

        services.AddCoreAITool<EmailStoreOrderLinksTool>(EmailStoreOrderLinksTool.TheName)
            .WithTitle(S["Email Store Order Links"])
            .WithDescription(S["For a shopper, signed in or not: emails the links to every order placed with an email address in the last year, to that address only. The answer never says whether the address has orders."])
            .WithCategory(S["Commerce"])
            .AsExternal()
            .Selectable();

        services
            .MarkAIToolAnonymousSafe(FindStoreOrderTool.TheName)
            .MarkAIToolAnonymousSafe(EmailStoreOrderLinksTool.TheName);
    }
}
