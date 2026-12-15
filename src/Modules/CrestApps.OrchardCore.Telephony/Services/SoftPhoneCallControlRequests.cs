using CrestApps.OrchardCore.SignalR.Core;
using CrestApps.OrchardCore.Telephony.Hubs;
using Microsoft.AspNetCore.SignalR;
using OrchardCore.Environment.Shell;
using OrchardCore.Locking.Distributed;

namespace CrestApps.OrchardCore.Telephony.Services;

/// <summary>
/// Sends a call control (hang up, hold, resume, mute, unmute, keypad digits, transfer, merge) to a user's own open soft
/// phones as a <c>CallControlRequested</c> message. The phone carries it out on the call it shows through the same hub
/// commands its buttons send, so the hub's checks, the transfer target policy and the browser's own hold and mute (which
/// some providers, such as Telnyx WebRTC, only do in the browser) all apply. With no soft phone open it reaches nobody.
/// </summary>
internal sealed class SoftPhoneCallControlRequests
{
    /// <summary>
    /// The name of the message the soft phone listens to.
    /// </summary>
    public const string MessageName = "CallControlRequested";

    // Longer than a request needs to reach every phone; the claim then expires on its own.
    private static readonly TimeSpan _claimExpiration = TimeSpan.FromMinutes(1);

    private readonly IHubContext<TelephonyHub> _hubContext;
    private readonly IDistributedLock _distributedLock;
    private readonly string _tenantName;

    /// <summary>
    /// Initializes a new instance of the <see cref="SoftPhoneCallControlRequests"/> class.
    /// </summary>
    /// <param name="hubContext">The telephony hub's context.</param>
    /// <param name="distributedLock">The lock a phone claims a request with.</param>
    /// <param name="shellSettings">The tenant's settings.</param>
    public SoftPhoneCallControlRequests(IHubContext<TelephonyHub> hubContext, IDistributedLock distributedLock, ShellSettings shellSettings)
    {
        _hubContext = hubContext;
        _distributedLock = distributedLock;
        _tenantName = shellSettings.Name;
    }

    /// <summary>
    /// Sends the control to every soft phone the user has open.
    /// </summary>
    /// <param name="userId">The user whose own soft phones receive it.</param>
    /// <param name="request">The control.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public Task RequestAsync(string userId, SoftPhoneCallControlRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(userId);
        ArgumentNullException.ThrowIfNull(request);

        request.Id = Guid.NewGuid().ToString("n");

        return _hubContext.Clients
            .Group(TenantSignalRGroupName.ForUser(_tenantName, userId))
            .SendAsync(MessageName, request, cancellationToken);
    }

    /// <summary>
    /// Claims a request for one phone. Every open tab and device of the user gets the request and shows the same call, so
    /// a control that must not run twice, such as keypad digits, is run by the first phone that claims it.
    /// </summary>
    /// <param name="userId">The user whose phone claims it.</param>
    /// <param name="requestId">The request's id.</param>
    /// <returns><see langword="true"/> for the first phone that claims the request; otherwise, <see langword="false"/>.</returns>
    public async Task<bool> ClaimAsync(string userId, string requestId)
    {
        if (string.IsNullOrEmpty(userId) || string.IsNullOrEmpty(requestId) || requestId.Length > 64)
        {
            return false;
        }

        // Kept until it expires, never released: a phone that asks later must not get it.
        var (_, claimed) = await _distributedLock.TryAcquireLockAsync($"SoftPhoneCallControl:{userId}:{requestId}", TimeSpan.Zero, _claimExpiration);

        return claimed;
    }
}

/// <summary>
/// A call control for a user's own soft phone.
/// </summary>
internal sealed class SoftPhoneCallControlRequest
{
    /// <summary>
    /// Gets or sets the request's id, which one phone claims before it runs a control that must not run twice.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets the control: hangup, hold, resume, mute, unmute, digits, transfer or merge.
    /// </summary>
    public string Action { get; set; }

    /// <summary>
    /// Gets or sets the keypad digits to send, for digits.
    /// </summary>
    public string Digits { get; set; }

    /// <summary>
    /// Gets or sets the number or extension to transfer to, for transfer.
    /// </summary>
    public string Target { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the target is an internal extension, for transfer.
    /// </summary>
    public bool IsExtension { get; set; }

    /// <summary>
    /// Gets or sets blind or warm, for transfer.
    /// </summary>
    public string Mode { get; set; }
}
