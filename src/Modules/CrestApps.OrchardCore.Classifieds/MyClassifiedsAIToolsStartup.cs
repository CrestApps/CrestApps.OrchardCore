using CrestApps.Core.AI;
using CrestApps.OrchardCore.Classifieds.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Classifieds;

/// <summary>
/// Registers the self-service listing AI tools whenever the Classifieds and AI features are on. They act only for the
/// signed-in poster, on their own listings, as their My listings page does; renewing asks for approval.
/// </summary>
[Feature(ClassifiedsConstants.Feature)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class MyClassifiedsAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MyClassifiedsAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public MyClassifiedsAIToolsStartup(IStringLocalizer<MyClassifiedsAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListMyClassifiedsTool>(ListMyClassifiedsTool.TheName)
            .WithTitle(S["List My Classifieds"])
            .WithDescription(S["Lists the signed-in poster's own classified listings with status, place, expiry and featured date, the paid upgrades they can buy for a listing, and the pages to post a new one. It works only for the person asking."])
            .WithCategory(S["My Account"])
            .Selectable();

        services.AddCoreAITool<SaveMyClassifiedTool>(SaveMyClassifiedTool.TheName)
            .WithTitle(S["Save My Classified"])
            .WithDescription(S["Changes the place of one of the signed-in poster's own listings: a place name, and a latitude and longitude together so it is found by distance. When the listing's type needs approval, the change takes the listing down until a moderator approves it again. Its title, text, pictures and price are changed on its edit page."])
            .WithCategory(S["My Account"])
            .Selectable();

        services.AddCoreAITool<RenewMyClassifiedTool>(RenewMyClassifiedTool.TheName)
            .WithTitle(S["Renew My Classified"])
            .WithDescription(S["Runs one of the signed-in poster's approved or expired listings for another term, free: from its end while it is shown, or from now when it expired. It works only on the person's own listings."])
            .WithCategory(S["My Account"])
            .RequireApproval()
            .Selectable();

        services.AddCoreAITool<UpgradeMyClassifiedTool>(UpgradeMyClassifiedTool.TheName)
            .WithTitle(S["Upgrade My Classified"])
            .WithDescription(S["Puts a paid upgrade (feature or bump) for one of the signed-in poster's own listings in their cart and returns the cart link; they pay it at checkout and the listing is upgraded once paid. Nothing is paid here."])
            .WithCategory(S["My Account"])
            .Selectable();
    }
}

/// <summary>
/// Registers the listing search AI tool whenever the Classifieds and AI features are on. Any visitor may use it, as the
/// site's Listings search page; it returns only the listings shown on the site.
/// </summary>
[Feature(ClassifiedsConstants.Feature)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class ClassifiedSearchAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ClassifiedSearchAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ClassifiedSearchAIToolsStartup(IStringLocalizer<ClassifiedSearchAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<SearchClassifiedsTool>(SearchClassifiedsTool.TheName)
            .WithTitle(S["Search Classifieds"])
            .WithDescription(S["Finds the classified listings shown on the site: of a type, by words in the title, and near a place when a latitude and longitude are given, featured ones first. Returns each listing's title, type, place, distance and link. Any visitor may search."])
            .WithCategory(S["Classifieds"])
            .Selectable();
    }
}
