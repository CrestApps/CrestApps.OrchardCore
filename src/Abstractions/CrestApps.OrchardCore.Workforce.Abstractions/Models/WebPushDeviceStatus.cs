namespace CrestApps.OrchardCore.Workforce.Models;

/// <summary>
/// Whether a device a worker turned push notifications on for still gets them.
/// </summary>
public enum WebPushDeviceStatus
{
    /// <summary>
    /// The device gets the worker's notifications.
    /// </summary>
    Notified,

    /// <summary>
    /// The worker has more devices than the site allows, and this isn't one of the newest, so it gets nothing.
    /// </summary>
    OverLimit,

    /// <summary>
    /// The site no longer sends to the push service of this device's browser, so it gets nothing.
    /// </summary>
    PushServiceNotAllowed,

    /// <summary>
    /// The site can't send push notifications to any device: it lost the data protection keys its own push key is protected
    /// with.
    /// </summary>
    SiteCannotSend,
}
