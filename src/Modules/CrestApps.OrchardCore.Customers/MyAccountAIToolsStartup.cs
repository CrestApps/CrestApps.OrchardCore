using CrestApps.Core.AI;
using CrestApps.OrchardCore.Customers.AI;
using CrestApps.OrchardCore.Customers.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Customers;

/// <summary>
/// Registers the self-service customer AI tools whenever the Customers and AI features are on. They act only for the
/// signed-in customer, on their own profile, as their account pages do, and need <c>ManageOwnCustomerProfile</c>;
/// deleting an address asks for approval.
/// </summary>
[Feature(CustomersConstants.Features.Customers)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class MyAccountAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MyAccountAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public MyAccountAIToolsStartup(IStringLocalizer<MyAccountAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<GetMyCustomerProfileTool>(GetMyCustomerProfileTool.TheName)
            .WithTitle(S["Get My Customer Profile"])
            .WithDescription(S["Shows the signed-in customer's own details: names, kind, company, email, phone and marketing choice, their address book, and, when the store offers them, their store credit, loyalty points and referral link. It takes no customer and works only for the person asking."])
            .WithCategory(S["My Account"])
            .Selectable();

        services.AddCoreAITool<SaveMyCustomerProfileTool>(SaveMyCustomerProfileTool.TheName)
            .WithTitle(S["Save My Customer Profile"])
            .WithDescription(S["Changes the signed-in customer's own details: whether they buy as a person or a business, names, company name, phone and whether they accept marketing e-mail. Only the fields given change. Their e-mail belongs to their user account and their tax id is changed on their account page only."])
            .WithCategory(S["My Account"])
            .Selectable();

        services.AddCoreAITool<SaveMyAddressTool>(SaveMyAddressTool.TheName)
            .WithTitle(S["Save My Address"])
            .WithDescription(S["Adds an address to the signed-in customer's own address book or changes one by its id, after checking it against the country's rules; can make it their default billing or shipping address. It works only for the person asking."])
            .WithCategory(S["My Account"])
            .Selectable();

        services.AddCoreAITool<DeleteMyAddressTool>(DeleteMyAddressTool.TheName)
            .WithTitle(S["Delete My Address"])
            .WithDescription(S["Deletes an address from the signed-in customer's own address book. Orders that used it keep their copy of the address. It works only for the person asking."])
            .WithCategory(S["My Account"])
            .AsDestructive()
            .Selectable();
    }
}
