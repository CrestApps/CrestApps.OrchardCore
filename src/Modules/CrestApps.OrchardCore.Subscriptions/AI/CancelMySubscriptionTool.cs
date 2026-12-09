using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Subscriptions.AI;

/// <summary>
/// Cancels one of the signed-in customer's own subscriptions, as their subscription pages do
/// (<see cref="CustomerSubscriptionService.CancelOwnAsync"/>): by default at the end of the period already paid for,
/// because they bought that time, or now when asked. It is recorded as canceled by the subscriber, and the payment
/// provider is told to stop billing. Someone else's subscription reads as not found. Canceling never refunds, and a
/// canceled subscription is not restarted: the customer subscribes again. It asks for approval.
/// </summary>
internal sealed class CancelMySubscriptionTool : MySubscriptionsToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "cancelMySubscription";

    /// <summary>
    /// The reason recorded, as the customer's pages record it.
    /// </summary>
    public const string Reason = "Canceled by the subscriber.";

    private static readonly JsonElement _jsonSchema = Schema("""
        {
          "type": "object",
          "properties": {
            "subscriptionId": { "type": "string", "description": "The subscription's id, from listMySubscriptions." },
            "atPeriodEnd": { "type": "boolean", "description": "true (the default) to keep access until the end of the period already paid for and stop it renewing; false to end access now." }
          },
          "required": ["subscriptionId"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Cancels one of the signed-in customer's own subscriptions, at the end of the paid period (the default) or now. It never refunds, and can't be undone: the customer subscribes again.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (GetOwnerId(caller) is not { } ownerId)
        {
            return NotAllowedMessage;
        }

        if (arguments.ContainsKey("atPeriodEnd") && ReadBool(arguments, "atPeriodEnd") is null)
        {
            return "Nothing was canceled: atPeriodEnd must be true (keep access to the end of the paid period) or false (end it now).";
        }

        var atPeriodEnd = ReadBool(arguments, "atPeriodEnd") ?? true;
        var subscriptionId = ReadString(arguments, "subscriptionId");
        var customerSubscriptions = services.GetRequiredService<CustomerSubscriptionService>();
        var subscription = await customerSubscriptions.FindOwnAsync(ownerId, subscriptionId);

        // Someone else's subscription and a missing one read the same.
        if (subscription is null)
        {
            return $"Nothing was canceled: you have no subscription with the id '{subscriptionId}'. Use listMySubscriptions to find it.";
        }

        if (subscription.Status == SubscriptionStatus.Expired)
        {
            return $"Nothing was canceled: your subscription '{subscription.Title}' has already ended.";
        }

        if (subscription.Status == SubscriptionStatus.Canceled && subscription.CancelAtPeriodEnd == atPeriodEnd)
        {
            return $"Nothing was changed: your subscription '{subscription.Title}' is already canceled that way.";
        }

        var changed = await customerSubscriptions.CancelOwnAsync(subscription, atPeriodEnd, Reason, cancellationToken);

        if (await CommitAsync(services, cancellationToken) is { } saveError)
        {
            return saveError;
        }

        changed ??= subscription;

        if (changed.Status != SubscriptionStatus.Canceled)
        {
            return $"Nothing was canceled: your subscription '{subscription.Title}' is {ToCamel(changed.Status.ToString())} and the cancellation was not applied. Contact the store.";
        }

        var result = await DescribeOwnAsync(services, changed, services.GetRequiredService<IClock>().UtcNow);

        result["message"] = atPeriodEnd
            ? $"Your subscription '{changed.Title}' will not renew. You keep access until the end of the period you have paid for; nothing more will be billed."
            : $"Your subscription '{changed.Title}' was canceled and access ended now. Nothing more will be billed.";
        result["refunded"] = false;

        return Json(result);
    }
}
