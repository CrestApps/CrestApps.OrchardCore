using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CrestApps.OrchardCore.Seo.Markdown;
using CrestApps.OrchardCore.Seo.Models;
using CrestApps.OrchardCore.Seo.Services;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Cache;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Seo.LlmsTxt;

/// <summary>
/// Builds <c>llms.txt</c> and <c>llms-full.txt</c> from the <see cref="ILlmsTxtSectionProvider"/>s, and keeps them in
/// the memory cache until content is published, unpublished or removed, the settings change, or the cache time ends.
/// </summary>
internal sealed class LlmsTxtService
{
    /// <summary>
    /// The signal that empties the cache of both files.
    /// </summary>
    public const string CacheSignal = "CrestApps.Seo.LlmsTxt";

    private readonly IEnumerable<ILlmsTxtSectionProvider> _providers;
    private readonly IContentMarkdownRenderer _markdownRenderer;
    private readonly ContentItemUrlResolver _urlResolver;
    private readonly ISiteService _siteService;
    private readonly IMemoryCache _memoryCache;
    private readonly ISignal _signal;
    private readonly IClock _clock;
    private readonly ShellSettings _shellSettings;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="LlmsTxtService"/> class.
    /// </summary>
    /// <param name="providers">The section providers.</param>
    /// <param name="markdownRenderer">The renderer of the pages' Markdown, for <c>llms-full.txt</c>.</param>
    /// <param name="urlResolver">The resolver of the site's URL.</param>
    /// <param name="siteService">The site service.</param>
    /// <param name="memoryCache">The memory cache.</param>
    /// <param name="signal">The signal that empties the cache.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="shellSettings">The tenant's settings, which name the cache entries.</param>
    /// <param name="logger">The logger.</param>
    public LlmsTxtService(
        IEnumerable<ILlmsTxtSectionProvider> providers,
        IContentMarkdownRenderer markdownRenderer,
        ContentItemUrlResolver urlResolver,
        ISiteService siteService,
        IMemoryCache memoryCache,
        ISignal signal,
        IClock clock,
        ShellSettings shellSettings,
        ILogger<LlmsTxtService> logger)
    {
        _providers = providers;
        _markdownRenderer = markdownRenderer;
        _urlResolver = urlResolver;
        _siteService = siteService;
        _memoryCache = memoryCache;
        _signal = signal;
        _clock = clock;
        _shellSettings = shellSettings;
        _logger = logger;
    }

    /// <summary>
    /// Gets a file from the cache, or builds it.
    /// </summary>
    /// <param name="variant">Which file.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file, or <see langword="null"/> when the settings do not serve it.</returns>
    public async Task<LlmsTxtFile> GetAsync(LlmsTxtVariant variant, CancellationToken cancellationToken = default)
    {
        var settings = await _siteService.GetSettingsAsync<LlmsTxtSettings>();

        if (!IsServed(settings, variant))
        {
            return null;
        }

        // The settings are part of the key, so a change made by a recipe or a deployment is seen at once too. So is the
        // site's address: without a base URL in the site settings, links come from the request's host, and one request
        // must not decide the links every other visitor gets.
        var baseUrl = await _urlResolver.GetBaseUrlAsync();
        var key = $"{CacheSignal}:{_shellSettings.Name}:{variant}:{Hash(baseUrl)}:{Hash(JsonSerializer.Serialize(settings))}";

        if (_memoryCache.TryGetValue(key, out LlmsTxtFile cached))
        {
            return cached;
        }

        var content = await BuildAsync(variant, settings, cancellationToken);
        var file = new LlmsTxtFile(content, $"\"{Hash(content)}\"", _clock.UtcNow);

        var options = new MemoryCacheEntryOptions()
            .SetAbsoluteExpiration(TimeSpan.FromMinutes(Math.Clamp(settings.CacheMinutes, 1, 24 * 60)))
            .AddExpirationToken(_signal.GetToken(CacheSignal));

        _memoryCache.Set(key, file, options);

        return file;
    }

    /// <summary>
    /// Builds a file without the cache, such as for the settings preview.
    /// </summary>
    /// <param name="variant">Which file.</param>
    /// <param name="settings">The settings to build it with.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The Markdown.</returns>
    public async Task<string> BuildAsync(LlmsTxtVariant variant, LlmsTxtSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var context = new LlmsTxtBuildContext(variant, await _urlResolver.GetBaseUrlAsync(), cancellationToken);

        foreach (var provider in _providers.OrderBy(provider => provider.Order))
        {
            try
            {
                await provider.ContributeAsync(context);
            }
            catch (Exception ex) when (!ex.IsFatal() && ex is not OperationCanceledException)
            {
                // One broken provider must not take the file down; the rest is still useful.
                _logger.LogError(ex, "The llms.txt provider '{Provider}' failed.", provider.GetType().FullName);
            }
        }

        var site = await _siteService.GetSiteSettingsAsync();

        if (variant == LlmsTxtVariant.Index)
        {
            return await LlmsTxtWriter.WriteAsync(context.Document, site.SiteName, cancellationToken: cancellationToken);
        }

        var remaining = Math.Max(1, settings.FullMaxItems);

        return await LlmsTxtWriter.WriteAsync(
            context.Document,
            site.SiteName,
            async link =>
            {
                if (link.ContentItem is null || remaining <= 0)
                {
                    return null;
                }

                remaining--;

                try
                {
                    return await _markdownRenderer.RenderAsync(link.ContentItem, cancellationToken);
                }
                catch (Exception ex) when (!ex.IsFatal() && ex is not OperationCanceledException)
                {
                    _logger.LogWarning(ex, "The Markdown of the content item '{ContentItemId}' could not be written to llms-full.txt.", link.ContentItemId);

                    return null;
                }
            },
            Math.Max(16, settings.FullMaxKilobytes) * 1024,
            cancellationToken);
    }

    /// <summary>
    /// Decides whether the settings serve a file.
    /// </summary>
    /// <param name="settings">The settings.</param>
    /// <param name="variant">Which file.</param>
    /// <returns><see langword="true"/> when the file is served.</returns>
    public static bool IsServed(LlmsTxtSettings settings, LlmsTxtVariant variant)
        => variant == LlmsTxtVariant.Index
            ? settings.Enabled
            : settings.Enabled && settings.FullEnabled;

    private static string Hash(string value)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)))[..16];
}

/// <summary>
/// A built <c>llms.txt</c> or <c>llms-full.txt</c>.
/// </summary>
/// <param name="Content">The Markdown.</param>
/// <param name="ETag">The entity tag of the content.</param>
/// <param name="BuiltUtc">When the file was built.</param>
internal sealed record LlmsTxtFile(string Content, string ETag, DateTime BuiltUtc);
