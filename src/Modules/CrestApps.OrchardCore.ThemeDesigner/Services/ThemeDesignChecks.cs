using CrestApps.Core.Services;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.SiteResources.Models;
using CrestApps.OrchardCore.SiteResources.Services;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.Liquid;
using OrchardCore.ResourceManagement;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// The checks a template or site resource passes before it goes into a draft or goes live, whoever changes it: a person,
/// the AI, a publish or a restore. They keep a mistake from making pages fail.
/// </summary>
internal sealed partial class ThemeDesignChecks
{
    /// <summary>
    /// The longest template name: the shape type or alternate it renders.
    /// </summary>
    public const int MaxTemplateNameLength = 255;

    /// <summary>
    /// The largest template a draft may hold, in characters.
    /// </summary>
    public const int MaxTemplateLength = 512 * 1024;

    private static readonly string[] _layoutResourceTypes = ["Meta", "HeadLink", "Stylesheet", "HeadScript", "FootScript"];

    private readonly ThemeDesignAccess _access;
    private readonly ILiquidTemplateManager _liquidTemplateManager;
    private readonly SiteResourceValidator _resourceValidator;
    private readonly INamedCatalogManager<SiteResource> _siteResourceManager;
    private readonly IResourceManager _resourceManager;

    internal readonly IStringLocalizer S;

    public ThemeDesignChecks(
        ThemeDesignAccess access,
        ILiquidTemplateManager liquidTemplateManager,
        SiteResourceValidator resourceValidator,
        INamedCatalogManager<SiteResource> siteResourceManager,
        IResourceManager resourceManager,
        IStringLocalizer<ThemeDesignChecks> stringLocalizer)
    {
        _access = access;
        _liquidTemplateManager = liquidTemplateManager;
        _resourceValidator = resourceValidator;
        _siteResourceManager = siteResourceManager;
        _resourceManager = resourceManager;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets what is wrong with a template on its own: its name, its length, its Liquid, and a layout's missing parts.
    /// </summary>
    public IReadOnlyList<string> CheckTemplate(string name, string content)
    {
        var errors = new List<string>();

        if (!IsValidTemplateName(name))
        {
            errors.Add(S["Give the template the name of the shape it renders, such as Layout, Content__BlogPost or Content_Summary__Article: letters, digits, underscores, dashes and dots."]);
        }

        if (string.IsNullOrWhiteSpace(content))
        {
            errors.Add(S["Enter the template's Liquid."]);
        }
        else if (content.Length > MaxTemplateLength)
        {
            errors.Add(S["A template can hold up to {0:N0} characters.", MaxTemplateLength]);
        }
        else if (!_liquidTemplateManager.Validate(content, out var liquidErrors))
        {
            errors.Add(S["The Liquid doesn't parse: {0}", string.Join(" ", liquidErrors)]);
        }
        else if (IsLayout(name) && GetMissingLayoutParts(content) is { Count: > 0 } missing)
        {
            errors.Add(S["A layout must keep {0}, or pages lose their content, styles or scripts.", string.Join(", ", missing)]);
        }

        return errors;
    }

    /// <summary>
    /// Gets what is wrong with a site resource among <paramref name="others"/>, the site as it would be with it.
    /// </summary>
    public async Task<IReadOnlyList<string>> CheckResourceAsync(SiteResource resource, ThemeDesignItemSet others)
        =>
        [
            .. _resourceValidator
                .Validate(resource, others.Resources.Where(other => !string.Equals(other.Name, resource.Name, StringComparison.OrdinalIgnoreCase)))
                .Select(error => error.ErrorMessage),
            .. await CheckAddedResourceRulesAsync(resource),
        ];

    /// <summary>
    /// Gets what is wrong with a site resource by the rules other modules add to the catalog. The catalog's own rules
    /// compare it with what is live now, so what they say is left out: the caller compares it with what will be live.
    /// </summary>
    public async Task<IReadOnlyList<string>> CheckAddedResourceRulesAsync(SiteResource resource)
    {
        var candidate = resource.Clone();

        candidate.ItemId = (await _siteResourceManager.FindByNameAsync(resource.Name))?.ItemId ?? candidate.ItemId;

        var ownErrors = (await _resourceValidator.ValidateAsync(candidate)).Select(error => error.ErrorMessage);
        var result = await _siteResourceManager.ValidateAsync(candidate);

        return result.Errors
            .Select(error => error.ErrorMessage)
            .Except(ownErrors, StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>
    /// Gets the templates <paramref name="changes"/> would make fail because they ask for something nothing defines.
    /// </summary>
    public IReadOnlyList<ThemeDesignBrokenTemplate> GetBrokenTemplates(ThemeDesignItemSet before, IReadOnlyCollection<ThemeDesignSnapshot> changes)
        => before.GetTemplatesBrokenBy(changes, _resourceManager, _access.IsAdminTemplatesEnabled);

    /// <summary>
    /// Gets the templates that fail already because they ask for something nothing defines.
    /// </summary>
    public IReadOnlyList<ThemeDesignBrokenTemplate> GetBrokenTemplates(ThemeDesignItemSet items)
        => items.GetBrokenTemplates(_resourceManager, _access.IsAdminTemplatesEnabled);

    /// <summary>
    /// Gets whether something defines the name of a tag among <paramref name="items"/>, a module or a theme.
    /// </summary>
    public bool IsDefined(ThemeResourceTag tag, ThemeDesignItemSet items)
        => ThemeResourceTags.CreateLookup(_resourceManager, items.Resources)(tag);

    /// <summary>
    /// Says why a template would fail.
    /// </summary>
    public string Describe(ThemeDesignBrokenTemplate broken)
    {
        var name = broken.Template.Name;
        var resource = broken.Tag.Name;

        if (!string.IsNullOrEmpty(broken.Tag.Version))
        {
            return S["The template '{0}' asks for version {1} of '{2}' by name, but nothing defines it, so every page that uses the template would fail. Correct the name or the version, or give the file's address in the tag.", name, broken.Tag.Version, resource];
        }

        return broken.Tag.IsScript
            ? S["The template '{0}' asks for the script '{1}' by name, but no module, theme or site resource defines it, so every page that uses the template would fail. Add the script first, or change the template.", name, resource]
            : S["The template '{0}' asks for the stylesheet '{1}' by name, but no module, theme or site resource defines it, so every page that uses the template would fail. Add the stylesheet first, or change the template.", name, resource];
    }

    /// <summary>
    /// Gets what a person calls a kind of item, such as "front-end template".
    /// </summary>
    public string DescribeKind(ThemeDesignChangeKind kind)
        => kind switch
        {
            ThemeDesignChangeKind.AdminTemplate => S["admin template"],
            ThemeDesignChangeKind.SiteResource => S["site resource"],
            _ => S["front-end template"],
        };

    /// <summary>
    /// Gets whether <paramref name="name"/> can name a shape template.
    /// </summary>
    /// <param name="name">The name to check.</param>
    internal static bool IsValidTemplateName(string name)
        => !string.IsNullOrEmpty(name) && name.Length <= MaxTemplateNameLength && TemplateNamePattern().IsMatch(name);

    /// <summary>
    /// Gets whether a template renders the page layout: <c>Layout</c> or one of its alternates.
    /// </summary>
    /// <param name="name">The template name.</param>
    internal static bool IsLayout(string name)
        => string.Equals(name, "Layout", StringComparison.OrdinalIgnoreCase) ||
            (name?.StartsWith("Layout_", StringComparison.OrdinalIgnoreCase) ?? false);

    /// <summary>
    /// Gets the tags a Liquid layout leaves out that every page needs: the page's content and the places the resource
    /// manager writes its meta tags, links, stylesheets and scripts.
    /// </summary>
    /// <param name="content">The layout's Liquid.</param>
    internal static IReadOnlyList<string> GetMissingLayoutParts(string content)
    {
        var missing = new List<string>();

        if (!RenderBodyPattern().IsMatch(content))
        {
            missing.Add("{% render_body %}");
        }

        foreach (var type in _layoutResourceTypes)
        {
            if (!Regex.IsMatch(content, $@"\{{%-?\s*resources\s+type:\s*[""']{type}[""']", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            {
                missing.Add($"{{% resources type: \"{type}\" %}}");
            }
        }

        return missing;
    }

    [GeneratedRegex("^[A-Za-z0-9_][A-Za-z0-9_.-]*$", RegexOptions.CultureInvariant)]
    private static partial Regex TemplateNamePattern();

    [GeneratedRegex(@"\{%-?\s*render_body\s*-?%\}", RegexOptions.CultureInvariant)]
    private static partial Regex RenderBodyPattern();
}
