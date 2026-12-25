using CrestApps.OrchardCore.AI.Core;
using System.Text.RegularExpressions;
using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.WebCrawlers;
using CrestApps.Core.AI.WebCrawlers.Strategies.Sitemap;
using CrestApps.OrchardCore.AI.WebCrawlers.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.AI.WebCrawlers.Drivers;

/// <summary>
/// Display driver for the sitemap crawl-strategy settings. Only renders for crawlers whose strategy is
/// <see cref="WebCrawlerConstants.Strategies.Sitemap"/>.
/// </summary>
internal sealed class SitemapWebCrawlerDisplayDriver : DisplayDriver<WebCrawler>
{
    private readonly IAIEndpointPolicy _endpointPolicy;

    private static readonly LocalizationSource _sourceSource = LocalizationSource.Create<SitemapWebCrawlerDisplayDriver>("Source");
    private static readonly LocalizationSource _crawlLimitsSource = LocalizationSource.Create<SitemapWebCrawlerDisplayDriver>("Crawl limits");

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SitemapWebCrawlerDisplayDriver"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SitemapWebCrawlerDisplayDriver(IAIEndpointPolicy endpointPolicy, IStringLocalizer<SitemapWebCrawlerDisplayDriver> stringLocalizer)
    {
        _endpointPolicy = endpointPolicy;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(WebCrawler crawler, BuildEditorContext context)
    {
        if (!IsSitemap(crawler))
        {
            return null;
        }

        return Combine(
            Initialize<SitemapWebCrawlerViewModel>("SitemapWebCrawlerSource_Edit", model => Populate(crawler, model))
                .Location(l => l.Zone("Content", "5").Card(_sourceSource, "20")),
            Initialize<SitemapWebCrawlerViewModel>("SitemapWebCrawlerLimits_Edit", model => Populate(crawler, model))
                .Location(l => l.Zone("Content", "5.1").Card(_crawlLimitsSource, "30")));
    }

    private static void Populate(WebCrawler crawler, SitemapWebCrawlerViewModel model)
    {
        if (crawler.TryGet<SitemapWebCrawlerMetadata>(out var metadata))
        {
            model.BaseUrl = metadata.BaseUrl;
            model.SitemapUrl = metadata.SitemapUrl;
            model.MaxPages = metadata.MaxPages;
            model.MaxConcurrentRequests = metadata.MaxConcurrentRequests;
            model.RequestTimeoutSeconds = metadata.RequestTimeoutSeconds;
            model.UserAgent = metadata.UserAgent;
            model.IncludeUrlPatterns = JoinPatterns(metadata.IncludeUrlPatterns);
            model.ExcludeUrlPatterns = JoinPatterns(metadata.ExcludeUrlPatterns);
        }
    }

    public override async Task<IDisplayResult> UpdateAsync(WebCrawler crawler, UpdateEditorContext context)
    {
        if (!IsSitemap(crawler))
        {
            return null;
        }

        var model = new SitemapWebCrawlerViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        if (string.IsNullOrWhiteSpace(model.BaseUrl) && string.IsNullOrWhiteSpace(model.SitemapUrl))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.BaseUrl), S["Provide a base URL or an explicit sitemap URL."]);
        }

        if (!string.IsNullOrWhiteSpace(model.BaseUrl) && !Uri.TryCreate(model.BaseUrl.Trim(), UriKind.Absolute, out _))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.BaseUrl), S["The base URL must be an absolute URL, for example https://example.com."]);
        }
        else if (!string.IsNullOrWhiteSpace(model.BaseUrl) && !_endpointPolicy.IsAllowed(model.BaseUrl))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.BaseUrl), S["This address is on the site's own network. Use a public address, or ask the host to allow a private network for AI connections."]);
        }

        if (!string.IsNullOrWhiteSpace(model.SitemapUrl) && !Uri.TryCreate(model.SitemapUrl.Trim(), UriKind.Absolute, out _))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.SitemapUrl), S["The sitemap URL must be an absolute URL, for example https://example.com/sitemap.xml."]);
        }
        else if (!string.IsNullOrWhiteSpace(model.SitemapUrl) && !_endpointPolicy.IsAllowed(model.SitemapUrl))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.SitemapUrl), S["This address is on the site's own network. Use a public address, or ask the host to allow a private network for AI connections."]);
        }

        ValidatePatterns(context, nameof(model.IncludeUrlPatterns), model.IncludeUrlPatterns);
        ValidatePatterns(context, nameof(model.ExcludeUrlPatterns), model.ExcludeUrlPatterns);

        crawler.Put(new SitemapWebCrawlerMetadata
        {
            BaseUrl = model.BaseUrl?.Trim(),
            SitemapUrl = model.SitemapUrl?.Trim(),
            MaxPages = model.MaxPages,
            MaxConcurrentRequests = model.MaxConcurrentRequests,
            RequestTimeoutSeconds = model.RequestTimeoutSeconds,
            UserAgent = string.IsNullOrWhiteSpace(model.UserAgent) ? null : model.UserAgent.Trim(),
            IncludeUrlPatterns = SplitPatterns(model.IncludeUrlPatterns),
            ExcludeUrlPatterns = SplitPatterns(model.ExcludeUrlPatterns),
        });

        return Edit(crawler, context);
    }

    private void ValidatePatterns(UpdateEditorContext context, string field, string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        foreach (var pattern in SplitPatterns(value))
        {
            try
            {
                _ = Regex.Match(string.Empty, pattern);
            }
            catch (ArgumentException)
            {
                context.Updater.ModelState.AddModelError(Prefix, field, S["'{0}' is not a valid regular expression.", pattern]);
            }
        }
    }

    private static bool IsSitemap(WebCrawler crawler)
        => string.Equals(crawler.Source, WebCrawlerConstants.Strategies.Sitemap, StringComparison.OrdinalIgnoreCase);

    private static string JoinPatterns(IEnumerable<string> patterns)
        => patterns is null ? null : string.Join('\n', patterns);

    private static List<string> SplitPatterns(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return [];
        }

        return value
            .Split(['\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();
    }
}
