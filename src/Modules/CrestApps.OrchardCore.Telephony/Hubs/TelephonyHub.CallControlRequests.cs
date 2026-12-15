using CrestApps.OrchardCore.Telephony.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;

namespace CrestApps.OrchardCore.Telephony.Hubs;

/// <summary>
/// The hub method a soft phone claims a call control with when the control was asked for from outside the phone.
/// </summary>
public sealed partial class TelephonyHub
{
    /// <summary>
    /// Claims a call control asked for from outside the phone, for the calling phone. Every open tab and device of the
    /// user gets such a request, so one that must not run twice is run only by the phone this returns true to.
    /// </summary>
    /// <param name="requestId">The request's id.</param>
    /// <returns><see langword="true"/> when this phone runs the control; otherwise, <see langword="false"/>.</returns>
    public async Task<bool> ClaimCallControl(string requestId)
    {
        var claimed = false;

        await ShellScope.UsingChildScopeAsync(async scope =>
        {
            if (!await AuthorizeAsync(scope.ServiceProvider))
            {
                LogHubActionUnauthorized("ClaimCallControl");

                return;
            }

            claimed = await scope.ServiceProvider.GetRequiredService<SoftPhoneCallControlRequests>().ClaimAsync(Context.UserIdentifier, requestId);
        });

        return claimed;
    }
}
