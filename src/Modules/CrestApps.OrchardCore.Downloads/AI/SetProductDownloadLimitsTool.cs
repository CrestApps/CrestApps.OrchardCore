using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Downloads.Models;
using CrestApps.OrchardCore.Downloads.Services;
using CrestApps.OrchardCore.Products.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Downloads.AI;

/// <summary>
/// Sets how many times a buyer of a digital product may download each file, and how many days their links work, as the
/// product's Digital Files card does, with its rules (<see cref="DigitalFilesPartRules"/>): none for the site's setting,
/// zero for no limit. The files themselves are uploaded on the card only and are never changed here. A buyer's
/// downloads keep the limits of the day they bought. Fields left out keep their values. It needs <c>EditContent</c> on
/// the product, as the product editor, and publishes the change unless asked to save a draft (<see cref="ProductChangeService"/>).
/// </summary>
internal sealed class SetProductDownloadLimitsTool : DownloadsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "setProductDownloadLimits";

    private static readonly JsonElement _jsonSchema = Schema($$"""
        {
          "type": "object",
          "properties": {
            "contentItemId": { "type": "string", "description": "The product's content item id, from listProducts." },
            "downloadLimit": { "type": ["integer", "null"], "description": "How many times a buyer may download each file, from 0 (no limit) to 10000; null to use the site's setting. Left out keeps it." },
            "linkLifetimeDays": { "type": ["integer", "null"], "description": "How many days a buyer's download links work, from 0 (they never expire) to 3650; null to use the site's setting. Left out keeps it." },
            "publish": { "type": "boolean", "description": "{{ProductChangeService.PublishDescription}}" }
          },
          "required": ["contentItemId"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Sets a digital product's download limit and link lifetime in days, or puts either back to the site's setting. Fields left out keep their values; the files are not changed.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => null;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var products = ProductChangeService.From(services);
        var (latest, type, error) = await products.LoadAsync(ReadString(arguments, "contentItemId"));

        if (latest is null)
        {
            return error;
        }

        if (!await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(caller, CommonPermissions.EditContent, latest))
        {
            return NotAllowedMessage;
        }

        if (!ProductChangeService.HasPart(type, nameof(DigitalFilesPart)))
        {
            return $"Nothing was changed: the product type '{latest.ContentType}' has no Digital Files part, so its products deliver no downloads. Add the part to the content type first.";
        }

        var current = latest.TryGet<DigitalFilesPart>(out var currentPart) ? currentPart : new DigitalFilesPart();
        var downloadLimit = current.DownloadLimit;
        var linkLifetimeDays = current.LinkLifetimeDays;

        if (arguments.ContainsKey("downloadLimit"))
        {
            if (!TryReadInt(arguments, "downloadLimit", out downloadLimit) || !DigitalFilesPartRules.IsDownloadLimit(downloadLimit))
            {
                return $"Nothing was changed: enter a number of downloads from 0 to {DigitalFilesPartRules.MaxDownloadLimit}, or null for the site's setting.";
            }
        }

        if (arguments.ContainsKey("linkLifetimeDays"))
        {
            if (!TryReadInt(arguments, "linkLifetimeDays", out linkLifetimeDays) || !DigitalFilesPartRules.IsLinkLifetimeDays(linkLifetimeDays))
            {
                return $"Nothing was changed: enter a number of days from 0 to {DigitalFilesPartRules.MaxLinkLifetimeDays}, or null for the site's setting.";
            }
        }

        var (item, published, saveError) = await products.SaveAsync(caller, latest, ReadBool(arguments, "publish") != false, version =>
            version.Alter<DigitalFilesPart>(part =>
            {
                part.DownloadLimit = downloadLimit;
                part.LinkLifetimeDays = linkLifetimeDays;
            }));

        if (item is null)
        {
            return saveError;
        }

        var saved = item.TryGet<DigitalFilesPart>(out var savedPart) ? savedPart : new DigitalFilesPart();
        var defaults = await services.GetRequiredService<ISiteService>().GetSettingsAsync<DownloadSettings>();

        return Json(new
        {
            contentItemId = item.ContentItemId,
            product = item.DisplayText,
            files = saved.Files?.Count ?? 0,
            downloadLimit = saved.DownloadLimit,
            linkLifetimeDays = saved.LinkLifetimeDays,
            siteDownloadLimit = defaults.DownloadLimit,
            siteLinkLifetimeDays = defaults.LinkLifetimeDays,
            published,
            message = (published ? "The download limits were saved and published." : "The download limits were saved in a draft; the shop uses them once the product is published.")
                + " They apply to later purchases; buyers who already bought keep the limits they got.",
        });
    }
}
