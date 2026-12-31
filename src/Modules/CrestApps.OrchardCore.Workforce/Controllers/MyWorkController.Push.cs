using CrestApps.OrchardCore.Workforce.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement.Notify;

namespace CrestApps.OrchardCore.Workforce.Controllers;

// The devices a worker gets push notifications on: turned on from the device itself, turned off from any.
public sealed partial class MyWorkController
{
    /// <summary>
    /// Turns push notifications on for this device.
    /// </summary>
    /// <param name="input">The browser's push subscription.</param>
    /// <returns>No content.</returns>
    [HttpPost]
    [Admin("my-work/push/subscribe")]
    public async Task<IActionResult> Subscribe([FromBody] PushSubscriptionInput input)
    {
        var (worker, denied) = await AuthorizeWorkerAsync();

        if (denied is not null)
        {
            return denied;
        }

        if (input is null || !Uri.TryCreate(input.Endpoint, UriKind.Absolute, out var endpoint) || endpoint.Scheme != Uri.UriSchemeHttps || string.IsNullOrEmpty(input.Keys?.P256dh) || string.IsNullOrEmpty(input.Keys?.Auth))
        {
            return BadRequest();
        }

        // An endpoint on the site's own network, or outside the allowed push services, is refused.
        if (await _pushService.SubscribeAsync(worker.ItemId, input.Endpoint, input.Keys.P256dh, input.Keys.Auth, Request.Headers.UserAgent.ToString(), HttpContext.RequestAborted) is not { } result)
        {
            return BadRequest();
        }

        // Shown when the page reloads: the device that was replaced gets no notifications any more, and can't be told itself.
        if (result.Replaced.Count > 0)
        {
            await _notifier.WarningAsync(H.Plural(
                _pushService.MaxDevicesPerWorker,
                "Push notifications are on for this device. They can be on for one device only, so they are off now for: {1}.",
                "Push notifications are on for this device. They can be on for up to {0} devices, so they are off now for the oldest: {1}.",
                string.Join("; ", result.Replaced.Select(device => string.IsNullOrEmpty(device.UserAgent) ? S["A device"].Value : device.UserAgent))));
        }

        return NoContent();
    }

    /// <summary>
    /// Turns push notifications off for a device.
    /// </summary>
    /// <param name="endpoint">The device's push endpoint.</param>
    /// <returns>A redirect to the settings page.</returns>
    [HttpPost]
    [Admin("my-work/push/unsubscribe")]
    public async Task<IActionResult> Unsubscribe(string endpoint)
    {
        var (worker, denied) = await AuthorizeWorkerAsync();

        if (denied is not null)
        {
            return denied;
        }

        await _pushService.UnsubscribeAsync(worker.ItemId, endpoint, HttpContext.RequestAborted);
        await _notifier.SuccessAsync(H["Push notifications are off for that device."]);

        return RedirectToAction(nameof(Settings));
    }
}
