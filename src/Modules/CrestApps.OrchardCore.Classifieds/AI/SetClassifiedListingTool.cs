using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Classifieds.Models;
using CrestApps.OrchardCore.Classifieds.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Classifieds.AI;

/// <summary>
/// Changes what staff set on a posted listing in its admin editor: its place and coordinates (with the editor's rules,
/// <see cref="ClassifiedPartRules"/>), when it expires and until when it is featured, given in the site's time zone. It
/// does not approve or reject a listing: <c>moderateClassified</c> does. It needs <c>ModerateClassifieds</c> and
/// <c>EditContent</c> on the listing; an approved listing stays shown with the change.
/// </summary>
internal sealed class SetClassifiedListingTool : ClassifiedsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "setClassifiedListing";

    private static readonly JsonElement _jsonSchema = Schema("""
        {
          "type": "object",
          "properties": {
            "listingId": { "type": "string", "description": "The listing's content item id, from listClassifieds." },
            "place": { "type": "string", "description": "The place shown on the listing, such as a town; empty clears it." },
            "latitude": { "type": ["number", "null"], "description": "The latitude (-90 to 90), with longitude; null for both to clear the coordinates." },
            "longitude": { "type": ["number", "null"], "description": "The longitude (-180 to 180), with latitude." },
            "expires": { "type": ["string", "null"], "description": "When the listing is taken down, in the site's time zone, such as 2027-01-31T23:59; null for never." },
            "featuredUntil": { "type": ["string", "null"], "description": "Until when the listing is featured, in the site's time zone; null to stop featuring it." }
          },
          "required": ["listingId"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Changes a posted listing's place and coordinates, when it expires and until when it is featured, as staff do in its editor.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => ClassifiedsPermissions.ModerateClassifieds;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var listingId = ReadString(arguments, "listingId");
        var item = listingId is null ? null : await services.GetRequiredService<IContentManager>().GetAsync(listingId, VersionOptions.Latest);

        if (item is null || !item.TryGet<ClassifiedPart>(out var current))
        {
            return $"Nothing was changed: no posted listing has the id '{listingId}'. Use listClassifieds to find it.";
        }

        if (!await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(caller, CommonPermissions.EditContent, item))
        {
            return NotAllowedMessage;
        }

        var place = arguments.ContainsKey("place") ? ReadString(arguments, "place") : current.Place;
        var latitude = arguments.ContainsKey("latitude") ? ReadString(arguments, "latitude") : ClassifiedPartRules.Format(current.Latitude);
        var longitude = arguments.ContainsKey("longitude") ? ReadString(arguments, "longitude") : ClassifiedPartRules.Format(current.Longitude);
        var expires = current.ExpiresUtc;
        var featuredUntil = current.FeaturedUntilUtc;
        var localClock = services.GetRequiredService<ILocalClock>();

        foreach (var (name, apply) in new (string, Action<DateTime?>)[] { ("expires", value => expires = value), ("featuredUntil", value => featuredUntil = value) })
        {
            if (!arguments.ContainsKey(name))
            {
                continue;
            }

            if (ReadString(arguments, name) is not { } text)
            {
                apply(null);

                continue;
            }

            if (!DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var local))
            {
                return $"Nothing was changed: {name} must be a date and time in the site's time zone, such as 2027-01-31T23:59.";
            }

            apply(await localClock.ToUtcLenientAsync(DateTime.SpecifyKind(local, DateTimeKind.Unspecified)));
        }

        var check = new ClassifiedPart();

        if (!ClassifiedPartRules.TryApplyLocation(check, place, latitude, longitude))
        {
            return "Nothing was changed: enter both a latitude (-90 to 90) and a longitude (-180 to 180), such as 47.6062 and -122.3321, or neither.";
        }

        item.Alter<ClassifiedPart>(part =>
        {
            ClassifiedPartRules.TryApplyLocation(part, place, latitude, longitude);
            part.ExpiresUtc = expires;
            part.FeaturedUntilUtc = featuredUntil;
        });

        await services.GetRequiredService<ClassifiedService>().SaveAsync(item);

        item.TryGet<ClassifiedPart>(out var saved);

        return Json(new
        {
            listingId = item.ContentItemId,
            title = item.DisplayText,
            status = ToCamel(saved.Status.ToString()),
            place = saved.Place,
            latitude = saved.Latitude,
            longitude = saved.Longitude,
            expires = await LocalTimeAsync(services, saved.ExpiresUtc),
            featuredUntil = await LocalTimeAsync(services, saved.FeaturedUntilUtc),
            message = "The listing was changed.",
        });
    }
}
