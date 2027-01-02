using System.Net;
using CrestApps.OrchardCore.Core.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.AI.Core;

/// <inheritdoc/>
/// <remarks>
/// Besides the text of the address, the host name is resolved and refused when any address it answers with is on the
/// site's own network. A name that does not resolve now is refused too, since it cannot be checked (review 11, C14),
/// unless the host allows a private network, where a private resolver may answer it only when it is called. The guarded
/// clients, the model providers' included, and the search clients the data sources build check the address again when they
/// connect. What does not go through an HTTP client gets this check only: a provider's realtime web socket, the Azure
/// Speech SDK and the Copilot CLI.
/// </remarks>
public sealed class AIEndpointPolicy : IAIEndpointPolicy
{
    private readonly bool _isDevelopment;
    private readonly AIEgressOptions _options;
    private readonly Func<string, IPAddress[]> _resolve;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIEndpointPolicy"/> class.
    /// </summary>
    public AIEndpointPolicy(IHostEnvironment hostEnvironment, IOptions<AIEgressOptions> options)
        : this(hostEnvironment, options, Dns.GetHostAddresses)
    {
    }

    internal AIEndpointPolicy(IHostEnvironment hostEnvironment, IOptions<AIEgressOptions> options, Func<string, IPAddress[]> resolve)
    {
        _isDevelopment = hostEnvironment?.IsDevelopment() == true;
        _options = options.Value;
        _resolve = resolve;
    }

    /// <inheritdoc/>
    public bool IsAllowed(string url)
        => AIEgress.IsAllowedEndpoint(url, _isDevelopment, _options) && !ResolvesInward(url);

    private bool ResolvesInward(string url)
    {
        if (!Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var uri))
        {
            return false;
        }

        string host;

        try
        {
            host = uri.IdnHost.Trim('[', ']');
        }
        catch (UriFormatException)
        {
            // A Unicode host with no DNS form, such as an unassigned character: nothing answers it, so it can't be checked.
            return true;
        }

        // An address literal and localhost were judged by their text already.
        if (IPAddress.TryParse(host, out _) || uri.IsLoopback)
        {
            return false;
        }

        return !EgressNetwork.IsAllowedHost(host, allowLoopback: _isDevelopment, _options?.AllowPrivateNetwork == true, _resolve);
    }
}
