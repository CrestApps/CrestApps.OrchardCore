using CrestApps.OrchardCore.Learning.Moodle.Core.Addresses;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace CrestApps.OrchardCore.Learning.Moodle.Services;

/// <summary>
/// Lets only addresses through that a Moodle site can have had.
/// </summary>
public sealed class MoodleAddressConstraint : IRouteConstraint
{
    /// <summary>
    /// The name of the constraint in a route.
    /// </summary>
    public const string Name = "moodleaddress";

    /// <summary>
    /// The order of the route. Every page of the site itself comes first.
    /// </summary>
    public const int Order = 10_000;

    /// <inheritdoc />
    public bool Match(HttpContext httpContext, IRouter route, string routeKey, RouteValueDictionary values, RouteDirection routeDirection)
        => routeDirection == RouteDirection.IncomingRequest && MoodleAddressReader.IsCandidate(values[routeKey] as string);
}
