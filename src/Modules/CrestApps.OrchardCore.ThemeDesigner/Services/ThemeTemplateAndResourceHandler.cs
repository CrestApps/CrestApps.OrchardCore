using CrestApps.OrchardCore.SiteResources.Models;
using CrestApps.OrchardCore.SiteResources.Services;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Storage;
using Microsoft.Extensions.Localization;
using OrchardCore.ResourceManagement;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// The rules of templates, stylesheets and scripts. They go together, because a template that asks for a stylesheet or
/// script nothing defines makes pages fail.
/// </summary>
internal sealed class ThemeTemplateAndResourceHandler : ThemeProfileItemHandlerBase
{
    private readonly ThemeProfileStore _store;
    private readonly ThemeSiteItems _siteItems;
    private readonly ThemeDesignChecks _checks;
    private readonly ISiteResourceService _siteResourceService;
    private readonly IResourceManager _resourceManager;

    internal readonly IStringLocalizer S;

    public ThemeTemplateAndResourceHandler(
        ThemeProfileStore store,
        ThemeSiteItems siteItems,
        ThemeDesignChecks checks,
        ISiteResourceService siteResourceService,
        IResourceManager resourceManager,
        IStringLocalizer<ThemeTemplateAndResourceHandler> stringLocalizer)
    {
        _store = store;
        _siteItems = siteItems;
        _checks = checks;
        _siteResourceService = siteResourceService;
        _resourceManager = resourceManager;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override async Task ChangingAsync(ThemeProfileChangingContext context, CancellationToken cancellationToken = default)
    {
        foreach (var item in context.Changed.Where(item => !item.Hidden && ThemeProfileItemKinds.IsResource(item.Kind)))
        {
            Complete(item);
        }

        var site = await _siteItems.GetAsync(cancellationToken);
        var after = new ThemeDesignItemSet(site, context.After);

        context.Errors.AddRange(await CheckAsync(context.Changed, after));

        if (context.Errors.Count > 0)
        {
            return;
        }

        foreach (var item in context.Changed.Where(item => !item.Hidden && item.Resource is not null))
        {
            if (_siteResourceService.Prepare(item.Resource) is { Count: > 0 } minifyErrors)
            {
                context.Errors.Add(S["The {0} has errors and can't be minified. Fix them, or turn minification off for it.", item.Resource.Type == SiteResourceType.Script ? S["script"] : S["stylesheet"]]);
                context.Errors.AddRange(minifyErrors);
            }
        }

        // Also when something is only taken away, which the site's own templates may still ask for. A template visitors get
        // that fails already is no reason to keep an item in the profile.
        var live = (await _store.GetPublishedAsync(cancellationToken)).Content;

        context.Errors.AddRange(after
            .GetTemplatesBrokenSince([new ThemeDesignItemSet(site, context.Before), new ThemeDesignItemSet(site, live)], context.Changed, _resourceManager)
            .Select(_checks.Describe));
    }

    /// <inheritdoc />
    public override async Task PublishingAsync(ThemeProfilePublishingContext context, CancellationToken cancellationToken = default)
    {
        // What the site has of its own may have changed since the items were saved, so everything is checked again.
        var site = await _siteItems.GetAsync(cancellationToken);
        var after = new ThemeDesignItemSet(site, context.After);

        context.Errors.AddRange(await CheckAsync(context.After.Items, after));
        context.Errors.AddRange(after
            .GetTemplatesBrokenSince([new ThemeDesignItemSet(site, context.Before)], context.After.Items, _resourceManager)
            .Select(_checks.Describe));
    }

    private async Task<IReadOnlyList<string>> CheckAsync(IEnumerable<ThemeProfileItem> items, ThemeDesignItemSet all)
    {
        var errors = new List<string>();

        foreach (var item in items.Where(item => !item.Hidden))
        {
            if (ThemeProfileItemKinds.IsTemplate(item.Kind))
            {
                errors.AddRange(_checks.CheckTemplate(item.Name, item.Content));
            }
            else if (ThemeProfileItemKinds.IsResource(item.Kind))
            {
                errors.AddRange(item.Resource is null
                    ? [S["Enter the content of '{0}'.", item.Name]]
                    : await _checks.CheckResourceAsync(item.Resource, all));
            }
        }

        return errors;
    }

    private static void Complete(ThemeProfileItem item)
    {
        if (item.Resource is not { } resource)
        {
            return;
        }

        resource.Themes = Clean(resource.Themes);
        resource.Dependencies = Clean(resource.Dependencies);
    }

    private static List<string> Clean(IEnumerable<string> values)
        => (values ?? [])
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
}
