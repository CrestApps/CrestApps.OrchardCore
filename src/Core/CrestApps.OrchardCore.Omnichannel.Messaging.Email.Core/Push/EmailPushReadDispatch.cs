using CrestApps.Core.Support;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Mailbox;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Scope;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Push;

/// <summary>
/// Reads the mailboxes a provider's push notification names, each on a fresh shell scope of its own, after the
/// notification is answered, so the provider never waits on the read. A read that fails is done again by the poller
/// within a few minutes.
/// </summary>
public static class EmailPushReadDispatch
{
    /// <summary>
    /// Reads the addresses' mailboxes in the background.
    /// </summary>
    /// <param name="shellHost">The shell host the scopes are created from.</param>
    /// <param name="shellSettings">The tenant's shell settings.</param>
    /// <param name="addressIds">The addresses.</param>
    /// <returns>A task that completes when every read has been handed to its scope.</returns>
    public static async Task RequestAsync(IShellHost shellHost, ShellSettings shellSettings, IEnumerable<string> addressIds)
    {
        ArgumentNullException.ThrowIfNull(shellHost);
        ArgumentNullException.ThrowIfNull(shellSettings);

        foreach (var addressId in addressIds ?? [])
        {
            if (string.IsNullOrEmpty(addressId))
            {
                continue;
            }

            var scope = await shellHost.GetScopeAsync(shellSettings);

            _ = scope.UsingAsync(async shellScope =>
            {
                try
                {
                    await shellScope.ServiceProvider.GetRequiredService<IEmailMailboxPoller>().ReadAddressAsync(addressId);
                }
                catch (Exception ex)
                {
                    shellScope.ServiceProvider.GetRequiredService<ILogger<IEmailInboundSource>>()
                        .LogError(ex, "Reading the mailbox of email address '{AddressId}' after a push notification failed; the poller reads it again.", addressId.SanitizeLogValue());
                }
            });
        }
    }
}
