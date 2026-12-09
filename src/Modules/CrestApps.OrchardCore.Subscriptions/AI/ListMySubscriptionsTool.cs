using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Subscriptions.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Subscriptions.AI;

/// <summary>
/// Lists the signed-in customer's own subscriptions, as their Subscriptions page does
/// (<see cref="CustomerSubscriptionService.ListOwnAsync"/>): plan, status, whether they still have access, amount and
/// currency, how often it bills, the next billing date and when the paid period ends, in their time zone. It acts only
/// for the caller and takes no user; the payment provider's ids are never returned.
/// </summary>
internal sealed class ListMySubscriptionsTool : MySubscriptionsToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "listMySubscriptions";

    private static readonly JsonElement _jsonSchema = Schema("""
        {
          "type": "object",
          "properties": {},
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Lists the signed-in customer's own subscriptions with plan, status, amount, how often it bills and the next billing date.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (GetOwnerId(caller) is not { } ownerId)
        {
            return NotAllowedMessage;
        }

        var subscriptions = await services.GetRequiredService<CustomerSubscriptionService>().ListOwnAsync(ownerId, cancellationToken);
        var utcNow = services.GetRequiredService<IClock>().UtcNow;
        var items = new List<object>();

        foreach (var subscription in subscriptions)
        {
            items.Add(await DescribeOwnAsync(services, subscription, utcNow));
        }

        return Json(new
        {
            items,
            total = items.Count,
            message = items.Count == 0 ? "You have no subscriptions." : null,
        });
    }
}
