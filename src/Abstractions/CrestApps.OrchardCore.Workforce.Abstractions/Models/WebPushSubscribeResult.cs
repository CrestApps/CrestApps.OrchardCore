namespace CrestApps.OrchardCore.Workforce.Models;

/// <summary>
/// What turning push notifications on for a device did.
/// </summary>
/// <param name="Subscription">The device's push subscription.</param>
/// <param name="Replaced">The worker's oldest devices that were removed to make room for this one, oldest last; usually none.</param>
public sealed record WebPushSubscribeResult(WebPushSubscription Subscription, IReadOnlyList<WebPushSubscription> Replaced);
