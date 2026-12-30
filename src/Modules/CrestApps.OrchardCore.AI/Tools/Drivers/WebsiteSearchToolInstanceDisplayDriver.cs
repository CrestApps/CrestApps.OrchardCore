using CrestApps.Core;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.AI.Tooling.Instances.Documentation;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.AI.Tools.Drivers;

/// <summary>
/// Display driver that captures the settings for the built-in live website search documentation tool
/// instance source. The instance queries a site's own search API on every request (defaulting to the
/// WordPress REST search endpoint) instead of crawling it, and maps the JSON response to results.
/// </summary>
internal sealed class WebsiteSearchToolInstanceDisplayDriver : DisplayDriver<AIToolInstance>
{
    private readonly IAIEndpointPolicy _endpointPolicy;

    private static readonly LocalizationSource _searchEndpointSource = LocalizationSource.Create<WebsiteSearchToolInstanceDisplayDriver>("Search endpoint");
    private static readonly LocalizationSource _responseMappingSource = LocalizationSource.Create<WebsiteSearchToolInstanceDisplayDriver>("Response mapping");

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="WebsiteSearchToolInstanceDisplayDriver"/> class.
    /// </summary>
    /// <param name="endpointPolicy">The policy that keeps the instance's addresses off the site's own network.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public WebsiteSearchToolInstanceDisplayDriver(IAIEndpointPolicy endpointPolicy, IStringLocalizer<WebsiteSearchToolInstanceDisplayDriver> stringLocalizer)
    {
        _endpointPolicy = endpointPolicy;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(AIToolInstance instance, BuildEditorContext context)
    {
        if (!IsSource(instance))
        {
            return null;
        }

        return Combine(
            Initialize<WebsiteSearchToolInstanceViewModel>("WebsiteSearchToolInstance_Edit", model => Populate(instance, model))
                .Location(l => l.Zone("Content", "5").Card(_searchEndpointSource, "20")),
            Initialize<WebsiteSearchToolInstanceViewModel>("WebsiteSearchToolInstanceMapping_Edit", model => Populate(instance, model))
                .Location(l => l.Zone("Content", "5").Card(_responseMappingSource, "30")));
    }

    public override async Task<IDisplayResult> UpdateAsync(AIToolInstance instance, UpdateEditorContext context)
    {
        if (!IsSource(instance))
        {
            return null;
        }

        var model = new WebsiteSearchToolInstanceViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        if (string.IsNullOrWhiteSpace(model.BaseUrl))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.BaseUrl), S["The base URL is required."]);
        }
        else if (!Uri.TryCreate(model.BaseUrl.Trim(), UriKind.Absolute, out var baseUrl) ||
            (baseUrl.Scheme != Uri.UriSchemeHttp && baseUrl.Scheme != Uri.UriSchemeHttps))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.BaseUrl), S["The base URL must be an absolute HTTP or HTTPS URL."]);
        }
        else if (!string.IsNullOrWhiteSpace(model.BaseUrl) && !_endpointPolicy.IsAllowed(model.BaseUrl))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.BaseUrl), S["This address is on the site's own network. Use a public address, or ask the host to allow a private network for AI connections."]);
        }

        if (string.IsNullOrWhiteSpace(model.SearchPath))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.SearchPath), S["The search endpoint path is required."]);
        }

        if (string.IsNullOrWhiteSpace(model.QueryParameter))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.QueryParameter), S["The query parameter name is required."]);
        }

        if (string.IsNullOrWhiteSpace(model.TitlePath))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.TitlePath), S["The title field path is required."]);
        }

        if (string.IsNullOrWhiteSpace(model.UrlPath))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.UrlPath), S["The URL field path is required."]);
        }

        if (model.MaxResults.HasValue && model.MaxResults.Value <= 0)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.MaxResults), S["The maximum results must be greater than zero."]);
        }

        instance.Put(new WebsiteSearchToolSettings
        {
            BaseUrl = model.BaseUrl?.Trim(),
            SearchPath = model.SearchPath?.Trim(),
            QueryParameter = model.QueryParameter?.Trim(),
            ExtraQuery = string.IsNullOrWhiteSpace(model.ExtraQuery) ? null : model.ExtraQuery.Trim(),
            ResultsPath = string.IsNullOrWhiteSpace(model.ResultsPath) ? null : model.ResultsPath.Trim(),
            TitlePath = model.TitlePath?.Trim(),
            UrlPath = model.UrlPath?.Trim(),
            SnippetPath = string.IsNullOrWhiteSpace(model.SnippetPath) ? null : model.SnippetPath.Trim(),
            MaxResults = model.MaxResults,
        });

        return Edit(instance, context);
    }

    private static bool IsSource(AIToolInstance instance)
        => string.Equals(instance.Source, DocumentationToolConstants.WebsiteSearchSourceName, StringComparison.OrdinalIgnoreCase);

    private static void Populate(AIToolInstance instance, WebsiteSearchToolInstanceViewModel model)
    {
        var settings = instance.GetOrCreate<WebsiteSearchToolSettings>();

        model.BaseUrl = settings.BaseUrl;
        model.SearchPath = settings.SearchPath;
        model.QueryParameter = settings.QueryParameter;
        model.ExtraQuery = settings.ExtraQuery;
        model.ResultsPath = settings.ResultsPath;
        model.TitlePath = settings.TitlePath;
        model.UrlPath = settings.UrlPath;
        model.SnippetPath = settings.SnippetPath;
        model.MaxResults = settings.MaxResults;
    }
}
