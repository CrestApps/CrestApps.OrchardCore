using System.Net;
using System.Net.Http;
using CrestApps.Core.AI.Services;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.Core.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.AI.Core;

/// <summary>
/// Keeps the endpoints AI features call (MCP HTTP connections, A2A agents, web crawlers, model providers) off the site's
/// own network, at save and at connect.
/// </summary>
public static class AIEgress
{
    /// <summary>
    /// The named HTTP clients the AI building blocks use, guarded by <see cref="AddAIEgressGuards"/>: the MCP, A2A and
    /// web crawler clients, the one the package's OAuth2 token service fetches a connection's token endpoint with, the
    /// HTTP API Request tool's and the documentation sources' clients, the Cartesia and ElevenLabs speech clients, and the
    /// model providers' clients (OpenAI, Azure OpenAI, Azure AI Inference, Ollama, Claude, Copilot and Custom LLM).
    /// </summary>
    public static readonly string[] GuardedClientNames =
    [
        "CrestApps.Mcp",
        "CrestApps.A2A",
        "CrestApps.WebCrawler",
        "DefaultOAuth2TokenService",
        "CrestApps.Core.AI.HttpApiRequest",
        "CrestApps.Documentation",
        "CrestApps.Cartesia",
        "CrestApps.ElevenLabs",
        "CrestApps.OpenAI",
        "CrestApps.AzureOpenAI",
        "CrestApps.AzureAIInference",
        "CrestApps.Ollama",
        "CrestApps.Claude",
        "CrestApps.Copilot",
        "CrestApps.CustomLlm",
    ];

    // The clients whose requests carry a connection's or tool's credential, and which CrestApps.Core keeps from following
    // a redirect: the MCP transport follows one itself, on the connection's own server only. Their handler is shared, so it
    // keeps no cookies either: a cookie would take the session of one connection to another.
    private static readonly HashSet<string> _noRedirectClientNames = new(StringComparer.Ordinal)
    {
        "CrestApps.Mcp",
        "CrestApps.A2A",
        "DefaultOAuth2TokenService",
        "CrestApps.Core.AI.HttpApiRequest",
        "CrestApps.OpenAI",
        "CrestApps.AzureOpenAI",
        "CrestApps.AzureAIInference",
        "CrestApps.Claude",
        "CrestApps.CustomLlm",
    };

    /// <summary>
    /// Whether an endpoint an administrator typed may be saved: http or https, never on the site's own network unless the
    /// host allows a private network. Plain http to a public host is allowed, as it is when the endpoint is called.
    /// </summary>
    /// <param name="url">The endpoint.</param>
    /// <param name="isDevelopment">Whether the site runs in development, where loopback over HTTP is allowed.</param>
    /// <param name="options">The host's options.</param>
    public static bool IsAllowedEndpoint(string url, bool isDevelopment, AIEgressOptions options)
    {
        if (options?.AllowPrivateNetwork != true)
        {
            return EgressNetwork.IsExternalUrl(url, isDevelopment);
        }

        if (!Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
            !string.IsNullOrEmpty(uri.UserInfo))
        {
            return false;
        }

        return !(IPAddress.TryParse(uri.Host.Trim('[', ']'), out var literal) && (EgressNetwork.IsLinkLocal(literal) || EgressNetwork.IsMetadataService(literal)));
    }

    /// <summary>
    /// Replaces the primary handler of the AI building blocks' HTTP clients with one that checks every address it
    /// connects to, redirects included. The clients that carry a connection's or tool's credential don't follow redirects;
    /// the others follow them through <see cref="CrossOriginRedirectHandler"/>, so no credential reaches another origin.
    /// The handler is set after every other configuration of the client, so a package
    /// that sets its own primary handler (the documentation sources do) cannot replace it, whatever order the features
    /// register in. The package's OAuth2 token service is replaced with one that sends the mTLS grant, which the package
    /// sends through a bare handler of its own, through the guard too. Calling it more than once registers the guard once.
    /// </summary>
    /// <param name="services">The service collection.</param>
    public static IServiceCollection AddAIEgressGuards(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        if (services.Any(descriptor => descriptor.ServiceType == typeof(AIEgressGuardMarker)))
        {
            return services;
        }

        services.AddSingleton<AIEgressGuardMarker>();

        // The package registers its token service with TryAdd, so this wins whichever registers first (review 11, C13).
        services.RemoveAll<IOAuth2TokenService>();
        services.AddScoped<IOAuth2TokenService, EgressGuardedOAuth2TokenService>();

        // The package's token service takes the mTLS handler factory since CrestApps.Core 2.0.0-preview.397. The mTLS
        // grant never reaches it (EgressGuardedOAuth2TokenService sends that grant itself, with a cache key bound to the
        // certificate), but EgressGuardedOAuth2TokenService builds the package's service for the other two grants, so the
        // factory must still resolve when the guards are added without the package's own registration.
        services.TryAddSingleton<IOAuth2MtlsHandlerFactory, DefaultOAuth2MtlsHandlerFactory>();
        services.TryAddSingleton(TimeProvider.System);

        foreach (var name in GuardedClientNames)
        {
            services.PostConfigure<HttpClientFactoryOptions>(name, options => options.HttpMessageHandlerBuilderActions.Add(builder =>
            {
                var serviceProvider = builder.Services;
                var isDevelopment = serviceProvider.GetService<IHostEnvironment>()?.IsDevelopment() == true;
                var allowPrivateNetwork = serviceProvider.GetService<IOptions<AIEgressOptions>>()?.Value.AllowPrivateNetwork == true;

                // A connect check another guard already put on the client (the tenant hierarchy's, in a parent or child
                // tenant) is kept and chained to, not replaced with the handler.
                var existingConnect = (builder.PrimaryHandler as SocketsHttpHandler)?.ConnectCallback;

                // Crawled sites commonly redirect (sitemap.xml to sitemap_index.xml); every hop is checked at connect. The
                // redirects are followed by the handler below, not by .NET, which would carry a connection's custom
                // headers (an MCP API key) and a token request's body to another origin.
                var handler = EgressNetwork.CreateHandler(isDevelopment, allowPrivateNetwork, allowRedirects: false, EgressNetwork.GetProxy(serviceProvider), existingConnect);
                builder.PrimaryHandler = handler;

                if (_noRedirectClientNames.Contains(name))
                {
                    handler.UseCookies = false;
                }
                else
                {
                    builder.AdditionalHandlers.Add(new CrossOriginRedirectHandler());
                }
            }));
        }

        return services;
    }

    // Marks a service collection the guards were added to.
    private sealed class AIEgressGuardMarker;
}
