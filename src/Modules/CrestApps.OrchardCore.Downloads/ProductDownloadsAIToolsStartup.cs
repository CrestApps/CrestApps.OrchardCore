using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI;
using CrestApps.OrchardCore.Downloads.AI;
using CrestApps.OrchardCore.Downloads.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Downloads;

/// <summary>
/// Registers <c>setProductDownloadLimits</c> when the Digital Downloads and AI features are on: a digital product's
/// download limit and link lifetime, with the Digital Files card's rules. It needs <c>EditContent</c> on the product and
/// publishes the change unless asked to save a draft. The generic content tool no longer changes the Digital Files part, whose files
/// can only come from the card's upload to the private store.
/// </summary>
[Feature(DownloadsConstants.Feature)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class ProductDownloadsAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProductDownloadsAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ProductDownloadsAIToolsStartup(IStringLocalizer<ProductDownloadsAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<SetProductDownloadLimitsTool>(SetProductDownloadLimitsTool.TheName)
            .WithTitle(S["Set Product Download Limits"])
            .WithDescription(S["Sets how many times a buyer of a digital product may download each file and how many days their download links work, or puts either back to the site's setting; 0 means no limit. Fields left out keep their values, and the files are not changed. Publishes the change unless asked to save a draft; later purchases get the new limits."])
            .WithCategory(S["Digital Downloads"])
            .Selectable();

        services.AddAIContentPartGuard(
            nameof(DigitalFilesPart),
            "the product's Digital Files card uploads the files to the private store and checks the download limits",
            SetProductDownloadLimitsTool.TheName);
    }
}

/// <summary>
/// Registers <c>listMyDownloads</c> when the Digital Downloads and AI features are on: the signed-in customer's own
/// downloads, as their Downloads page lists them, without the per-file download links.
/// </summary>
[Feature(DownloadsConstants.Feature)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class MyDownloadsAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MyDownloadsAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public MyDownloadsAIToolsStartup(IStringLocalizer<MyDownloadsAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListMyDownloadsTool>(ListMyDownloadsTool.TheName)
            .WithTitle(S["List My Downloads"])
            .WithDescription(S["Lists the signed-in customer's own downloads from their paid orders: file, product, order number, downloads left, expiry and whether each still works, plus the link to their Downloads page, where they download the files. Acts only for the signed-in customer."])
            .WithCategory(S["Digital Downloads"])
            .Selectable();
    }
}
