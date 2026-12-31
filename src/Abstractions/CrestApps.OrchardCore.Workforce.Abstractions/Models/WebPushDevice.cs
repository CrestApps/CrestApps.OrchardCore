namespace CrestApps.OrchardCore.Workforce.Models;

/// <summary>
/// A device a worker turned push notifications on for, and whether it still gets them.
/// </summary>
/// <param name="Subscription">The device's push subscription.</param>
/// <param name="Status">Whether the device gets notifications.</param>
public sealed record WebPushDevice(WebPushSubscription Subscription, WebPushDeviceStatus Status);
