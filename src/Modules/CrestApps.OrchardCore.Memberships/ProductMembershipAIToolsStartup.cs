using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI;
using CrestApps.OrchardCore.Memberships.AI;
using CrestApps.OrchardCore.Memberships.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Memberships;

/// <summary>
/// Registers <c>setProductMembership</c> when the Memberships and AI features are on: the roles a membership product
/// gives and for how long, with the Membership card's rules (never Anonymous, Authenticated or Administrator). It needs
/// <c>EditContent</c> on the product and publishes the change unless asked to save a draft. The generic content tool no longer
/// changes the Membership part, so a raw change can't make a purchase give a role the card refuses.
/// </summary>
[Feature(MembershipsConstants.Feature)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class ProductMembershipAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProductMembershipAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ProductMembershipAIToolsStartup(IStringLocalizer<ProductMembershipAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<SetProductMembershipTool>(SetProductMembershipTool.TheName)
            .WithTitle(S["Set Product Membership"])
            .WithDescription(S["Sets the roles a membership product puts its buyers in (at least one; never Anonymous, Authenticated or Administrator) and how many days one unit lasts, 0 for a membership that doesn't end. Fields left out keep their values. Publishes the change unless asked to save a draft; members who already bought keep what they got."])
            .WithCategory(S["Memberships"])
            .AsSecurity()
            .Selectable();

        services.AddAIContentPartGuard(
            nameof(MembershipPart),
            "the product's Membership card checks which roles a purchase may give (never Administrator) and how long it lasts",
            SetProductMembershipTool.TheName);
    }
}

/// <summary>
/// Registers <c>listMyMemberships</c> when the Memberships and AI features are on: the signed-in customer's own
/// memberships, as their Memberships page lists them.
/// </summary>
[Feature(MembershipsConstants.Feature)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class MyMembershipsAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MyMembershipsAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public MyMembershipsAIToolsStartup(IStringLocalizer<MyMembershipsAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListMyMembershipsTool>(ListMyMembershipsTool.TheName)
            .WithTitle(S["List My Memberships"])
            .WithDescription(S["Lists the signed-in customer's own memberships: what each is, the roles it gives them, whether it is active, expired or ended early, and when it started and ends. Acts only for the signed-in customer."])
            .WithCategory(S["Memberships"])
            .Selectable();
    }
}
