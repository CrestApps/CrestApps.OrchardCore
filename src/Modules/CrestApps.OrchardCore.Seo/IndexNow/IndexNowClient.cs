using System.Net.Http.Json;
using CrestApps.OrchardCore.Seo.Models;
using CrestApps.OrchardCore.Seo.Services;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Seo.IndexNow;

/// <summary>
/// Sends URLs to the IndexNow endpoint chosen in the settings, in batches of at most 10,000 as the protocol allows.
/// </summary>
internal sealed class IndexNowClient
{
    /// <summary>
    /// The name of the HTTP client.
    /// </summary>
    public const string HttpClientName = "CrestApps.Seo.IndexNow";

    /// <summary>
    /// The most URLs IndexNow takes in one request.
    /// </summary>
    internal const int BatchSize = 10_000;

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ISiteService _siteService;
    private readonly ContentItemUrlResolver _urlResolver;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="IndexNowClient"/> class.
    /// </summary>
    /// <param name="httpClientFactory">The HTTP client factory.</param>
    /// <param name="siteService">The site service.</param>
    /// <param name="urlResolver">The URL resolver, for the site's base URL.</param>
    /// <param name="logger">The logger.</param>
    public IndexNowClient(
        IHttpClientFactory httpClientFactory,
        ISiteService siteService,
        ContentItemUrlResolver urlResolver,
        ILogger<IndexNowClient> logger)
    {
        _httpClientFactory = httpClientFactory;
        _siteService = siteService;
        _urlResolver = urlResolver;
        _logger = logger;
    }

    /// <summary>
    /// Sends URLs of the site. URLs of other hosts are left out, as IndexNow rejects them.
    /// </summary>
    /// <param name="urls">The absolute URLs.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The number of URLs the endpoint accepted.</returns>
    public async Task<int> SubmitAsync(IReadOnlyCollection<string> urls, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(urls);

        var settings = await _siteService.GetSettingsAsync<IndexNowSettings>();

        if (!settings.Enabled || !IndexNowSettings.IsValidKey(settings.Key) || !IndexNowSettings.IsValidEndpoint(settings.Endpoint))
        {
            return 0;
        }

        var baseUrl = await _urlResolver.GetBaseUrlAsync();

        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var site) || site.IsLoopback)
        {
            // Search engines cannot fetch the key file of a site without a public address, so they would reject the
            // request.
            return 0;
        }

        var siteUrls = GetSiteUrls(urls, site.Host);

        if (siteUrls.Count == 0)
        {
            return 0;
        }

        var keyLocation = $"{baseUrl.TrimEnd('/')}/{settings.Key}.txt";
        var client = _httpClientFactory.CreateClient(HttpClientName);
        var accepted = 0;

        foreach (var batch in siteUrls.Chunk(BatchSize))
        {
            try
            {
                using var response = await client.PostAsJsonAsync(settings.Endpoint, new
                {
                    host = site.Host,
                    key = settings.Key,
                    keyLocation,
                    urlList = batch,
                }, cancellationToken);

                if (response.IsSuccessStatusCode)
                {
                    accepted += batch.Length;
                }
                else
                {
                    _logger.LogWarning("IndexNow did not accept {Count} URLs: the endpoint answered with HTTP status {StatusCode}.", batch.Length, (int)response.StatusCode);
                }
            }
            catch (Exception ex) when (!ex.IsFatal() && ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "IndexNow could not be reached; {Count} URLs were not sent.", batch.Length);
            }
        }

        return accepted;
    }

    /// <summary>
    /// Keeps the distinct HTTP or HTTPS URLs of a host.
    /// </summary>
    /// <param name="urls">The URLs.</param>
    /// <param name="host">The host.</param>
    /// <returns>The URLs to send.</returns>
    internal static IList<string> GetSiteUrls(IEnumerable<string> urls, string host)
        => urls
            .Where(url => Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
                (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp) &&
                string.Equals(uri.Host, host, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.Ordinal)
            .ToList();
}
