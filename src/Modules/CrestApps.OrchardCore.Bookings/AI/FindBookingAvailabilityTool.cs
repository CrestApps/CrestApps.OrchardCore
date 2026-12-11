using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Bookings.Models;
using CrestApps.OrchardCore.Bookings.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Bookings.AI;

/// <summary>
/// For a shopper, finds the published bookable products with room for a number of people on the dates they pick, as the
/// storefront's booking search page does (<see cref="BookingAvailabilitySearch"/>), with a link to each product's page
/// with the date picked. Anyone may use it: it shows only what the storefront shows anyone.
/// </summary>
internal sealed class FindBookingAvailabilityTool : BookingsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "findBookingAvailability";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "fromDate": {
          "type": "string",
          "description": "The first day, as yyyy-MM-dd in the store's time zone: a tour's earliest departure, a stay's check-in, or the day of a time slot."
        },
        "toDate": {
          "type": "string",
          "description": "As yyyy-MM-dd: the last day a departure may be on, or a stay's check-out. Default: the day after fromDate."
        },
        "people": {
          "type": "integer",
          "description": "How many people, 1 to 50. Default: 1."
        }
      },
      "required": ["fromDate"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    protected override bool ForShoppers => true;

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "For a shopper: finds the bookable products (tours, classes, rooms, time slots) with room for a number of people on the dates they pick, with the first date or time that has room, how many places are left and a link to the product's page with that date picked. The shopper books on that page.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (!BookingSchedule.TryParseDate(ReadString(arguments, "fromDate"), out var from))
        {
            return "Nothing was found: give fromDate as yyyy-MM-dd.";
        }

        var toText = ReadString(arguments, "toDate");
        DateOnly to;

        if (toText is null)
        {
            to = from.AddDays(1);
        }
        else if (!BookingSchedule.TryParseDate(toText, out to))
        {
            return "Nothing was found: give toDate as yyyy-MM-dd.";
        }

        if (!TryReadInt(arguments, "people", out var people))
        {
            return "Nothing was found: people must be a whole number.";
        }

        var found = await services.GetRequiredService<BookingAvailabilitySearch>().SearchAsync(from, to, people ?? 1, cancellationToken);
        var timeZone = await services.GetRequiredService<BookingCapacityService>().GetTimeZoneAsync();
        var httpContext = services.GetService<IHttpContextAccessor>()?.HttpContext;
        var linkGenerator = services.GetService<LinkGenerator>();

        return Json(new
        {
            fromDate = BookingSchedule.ToKey(from),
            toDate = BookingSchedule.ToKey(to > from ? to : from.AddDays(1)),
            people = Math.Clamp(people ?? 1, 1, BookingAvailabilitySearch.MaxPeople),
            timeZone = timeZone.Id,
            items = found.Select(result => new
            {
                productId = result.Item.ContentItemId,
                title = result.Item.DisplayText,
                kind = ToCamel(result.Part.Kind.ToString()),
                date = result.Date,
                end = result.End,
                starts = result.LocalStart.ToString(result.Part.Kind == BookingKind.TimeSlot ? "yyyy-MM-dd'T'HH:mm" : "yyyy-MM-dd", CultureInfo.InvariantCulture),
                remaining = result.Remaining,
                link = GetLink(linkGenerator, httpContext, result.DisplayRouteValues),
            }).ToList(),
            note = found.Count == 0
                ? "Nothing has room on those dates. Try other dates or fewer people."
                : found.Count >= BookingAvailabilitySearch.MaxResults
                    ? $"Only the first {BookingAvailabilitySearch.MaxResults} products are listed."
                    : null,
        });
    }

    private static string GetLink(LinkGenerator linkGenerator, HttpContext httpContext, RouteValueDictionary values)
    {
        if (linkGenerator is null || values is null)
        {
            return null;
        }

        try
        {
            return httpContext is null
                ? linkGenerator.GetPathByRouteValues(routeName: null, values)
                : linkGenerator.GetPathByRouteValues(httpContext, routeName: null, values);
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}
