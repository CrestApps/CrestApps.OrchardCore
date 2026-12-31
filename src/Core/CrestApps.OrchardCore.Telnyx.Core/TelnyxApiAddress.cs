using CrestApps.Core.Support;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Telnyx;

/// <summary>
/// The Telnyx REST API base address an administrator may set: an https address on <c>telnyx.com</c> or one of its
/// subdomains. Every Telnyx client sends the account's API key as a bearer token to this address, so any other host
/// (the cloud metadata service, an internal service) is refused when the setting is saved and ignored when it is read.
/// </summary>
public static class TelnyxApiAddress
{
    /// <summary>
    /// Gets whether an API base address may be saved. An empty one is allowed, and means the default.
    /// </summary>
    /// <param name="url">The address.</param>
    public static bool IsAllowed(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return true;
        }

        return Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) &&
            uri.Scheme == Uri.UriSchemeHttps &&
            string.IsNullOrEmpty(uri.UserInfo) &&
            (string.Equals(uri.IdnHost, "telnyx.com", StringComparison.OrdinalIgnoreCase) ||
             uri.IdnHost.EndsWith(".telnyx.com", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Returns the API base address to call, ending with <c>/</c>: the configured one when it is allowed, otherwise
    /// <see cref="TelnyxConstants.DefaultApiBaseUrl"/>.
    /// </summary>
    /// <param name="configured">The configured address, if any.</param>
    public static string Resolve(string configured)
    {
        if (string.IsNullOrWhiteSpace(configured) || !IsAllowed(configured))
        {
            return TelnyxConstants.DefaultApiBaseUrl;
        }

        var trimmed = configured.Trim();

        return trimmed.EndsWith('/') ? trimmed : trimmed + '/';
    }

    /// <summary>
    /// Returns the API base address to call, as <see cref="Resolve(string)"/> does, and logs a warning when the configured
    /// one isn't used: an address that reached the settings without the editor, such as from a recipe or appsettings, would
    /// otherwise be replaced without a word.
    /// </summary>
    /// <param name="configured">The configured address, if any.</param>
    /// <param name="setting">The setting the address comes from, as an administrator knows it.</param>
    /// <param name="logger">The logger.</param>
    public static string Resolve(string configured, string setting, ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(logger);

        if (!IsAllowed(configured) && logger.IsEnabled(LogLevel.Warning))
        {
            // Only the host: the rest of an address can hold a password or a token.
            var host = Uri.TryCreate(configured.Trim(), UriKind.Absolute, out var uri) && !string.IsNullOrEmpty(uri.Host) ? uri.Host : "(no host)";

            logger.LogWarning(
                "The Telnyx API base address in {Setting} is not used, and {DefaultAddress} is called instead: the API key is only sent to an https address on telnyx.com. Configured host: {Host}.",
                setting,
                TelnyxConstants.DefaultApiBaseUrl,
                host.SanitizeLogValue());
        }

        return Resolve(configured);
    }
}
