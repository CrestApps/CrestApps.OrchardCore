using CrestApps.Core.AI;
using CrestApps.OrchardCore.Accounts.B2B.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Accounts.B2B;

/// <summary>
/// Registers the self-service business buyer AI tools whenever the Accounts B2B and AI features are on. They act only for
/// the signed-in buyer, on the account they buy for, as the Business account page of their storefront account does;
/// deciding on an order asks for approval, since a rejected order is canceled and the buyer e-mailed.
/// </summary>
[Feature(B2BAccountsConstants.Feature)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class MyBusinessAccountAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MyBusinessAccountAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public MyBusinessAccountAIToolsStartup(IStringLocalizer<MyBusinessAccountAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<GetMyBusinessAccountTool>(GetMyBusinessAccountTool.TheName)
            .WithTitle(S["Get My Business Account"])
            .WithDescription(S["For a signed-in business buyer: shows the account they buy for, its payment terms, what it owes and the credit left, the monthly budget spent, their order limit, its locations, its recent orders and, for an account admin, the orders waiting for their approval. It takes no account and works only for the person asking."])
            .WithCategory(S["My Account"])
            .Selectable();

        services.AddCoreAITool<DecideMyBusinessOrderApprovalTool>(DecideMyBusinessOrderApprovalTool.TheName)
            .WithTitle(S["Decide My Business Order Approval"])
            .WithDescription(S["For a signed-in admin of the business account they buy for: approves or rejects a buyer's order that went over a limit or the budget, with a note. The buyer is e-mailed; an approved order can be paid, a rejected one is canceled."])
            .WithCategory(S["My Account"])
            .AsDestructive()
            .Selectable();
    }
}
