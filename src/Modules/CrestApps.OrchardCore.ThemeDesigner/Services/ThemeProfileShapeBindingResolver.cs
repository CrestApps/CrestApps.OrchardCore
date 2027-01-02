using System.Text.Encodings.Web;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using Microsoft.AspNetCore.Html;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Descriptors;
using OrchardCore.DisplayManagement.Implementation;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Theming;
using OrchardCore.Liquid;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Renders shapes with the templates of the profile the page is rendered with. It runs before Orchard Core's template
/// resolvers, so a profile's template wins over one the site has of its own, and one the profile leaves out falls back
/// to the theme's own, or to the shape's next template when the theme has none for it.
/// </summary>
internal sealed class ThemeProfileShapeBindingResolver : IShapeBindingResolver
{
    /// <summary>
    /// The start of the source of a binding that renders a profile's template.
    /// </summary>
    internal const string BindingSourcePrefix = "ThemeProfile/";

    /// <summary>
    /// The source of the binding that renders a shape without a template the profile leaves out.
    /// </summary>
    internal const string HiddenBindingSource = BindingSourcePrefix + "Hidden";

    private readonly IThemeProfileContext _profileContext;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ILiquidTemplateManager _liquidTemplateManager;
    private readonly IThemeManager _themeManager;
    private readonly IShapeTableManager _shapeTableManager;
    private readonly HtmlEncoder _htmlEncoder;

    private ThemeDesignScope? _scope;
    private ShapeTable _themeShapeTable;

    public ThemeProfileShapeBindingResolver(
        IThemeProfileContext profileContext,
        IHttpContextAccessor httpContextAccessor,
        ILiquidTemplateManager liquidTemplateManager,
        IThemeManager themeManager,
        IShapeTableManager shapeTableManager,
        HtmlEncoder htmlEncoder)
    {
        _profileContext = profileContext;
        _httpContextAccessor = httpContextAccessor;
        _liquidTemplateManager = liquidTemplateManager;
        _themeManager = themeManager;
        _shapeTableManager = shapeTableManager;
        _htmlEncoder = htmlEncoder;
    }

    public async Task<ShapeBinding> GetShapeBindingAsync(string shapeType)
    {
        // Called for every alternate of every shape, so the profile and the side of the site are worked out once.
        var profile = await _profileContext.GetActiveAsync();

        if (profile is not { Content.HasTemplates: true })
        {
            return null;
        }

        _scope ??= GetScope(_httpContextAccessor.HttpContext);

        var template = profile.Content.FindTemplate(_scope.Value, shapeType);

        // One that only leaves out the site's own template shows the admin theme's, which nobody can break here.
        if (template is null || (_scope == ThemeDesignScope.Admin && profile.LeavesAdminAlone && !template.Hidden))
        {
            return null;
        }

        if (!template.Hidden)
        {
            var content = template.Content;

            return new ShapeBinding
            {
                BindingName = shapeType,
                BindingSource = $"{BindingSourcePrefix}{shapeType}.liquid",
                BindingAsync = displayContext => _liquidTemplateManager.RenderHtmlContentAsync(content, _htmlEncoder, displayContext.Value),
            };
        }

        // The profile leaves the site's own template out: show what the theme renders without it.
        var themeBindings = await GetThemeBindingsAsync();

        if (themeBindings.TryGetValue(shapeType, out var themeBinding))
        {
            return new ShapeBinding
            {
                BindingName = themeBinding.BindingName,
                BindingSource = themeBinding.BindingSource,
                BindingAsync = displayContext => themeBinding.BindingAsync is null
                    ? Task.FromResult(displayContext.Value?.Metadata.ChildContent ?? HtmlString.Empty)
                    : themeBinding.BindingAsync(displayContext),
            };
        }

        // The theme has no template of its own for it. Leaving it to the other resolvers would render the site's own
        // template the profile leaves out, so the shape is rendered with its next template here.
        return new ShapeBinding
        {
            BindingName = shapeType,
            BindingSource = HiddenBindingSource,
            BindingAsync = displayContext => RenderWithoutAsync(shapeType, displayContext),
        };
    }

    /// <summary>
    /// Gets the side of the site a request is for. Shapes are also rendered without one, such as for an e-mail.
    /// </summary>
    /// <param name="httpContext">The request, if any.</param>
    internal static ThemeDesignScope GetScope(HttpContext httpContext)
        => httpContext is not null && AdminAttribute.IsApplied(httpContext) ? ThemeDesignScope.Admin : ThemeDesignScope.Site;

    /// <summary>
    /// Gets the templates Orchard Core tries after <paramref name="hidden"/> for a shape, in its order: the shape's
    /// alternates, the last one first, then its type and the shorter forms of the type.
    /// </summary>
    /// <param name="hidden">The shape type or alternate whose template the profile leaves out.</param>
    /// <param name="shape">The shape that is rendered.</param>
    internal static List<string> GetNextTemplates(string hidden, IShape shape)
    {
        var names = shape?.Metadata is { } metadata ? GetTemplateNames(metadata) : [];
        var index = names.FindIndex(name => string.Equals(name, hidden, StringComparison.OrdinalIgnoreCase));

        // Not a template of the shape itself, such as a wrapper around it: only its own shorter forms come after it.
        if (index < 0)
        {
            names.Clear();
            AddWithShorterForms(names, hidden);
            index = 0;
        }

        return names
            .Skip(index + 1)
            .Where(name => !string.Equals(name, hidden, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    /// <summary>
    /// Gets the templates Orchard Core tries for a shape, in its order: the shape's alternates, the last one first, then
    /// its type and the shorter forms of the type.
    /// </summary>
    /// <param name="metadata">The shape's metadata.</param>
    internal static List<string> GetTemplateNames(ShapeMetadata metadata)
    {
        var names = new List<string>();

        for (var i = metadata.Alternates.Count - 1; i >= 0; i--)
        {
            names.Add(metadata.Alternates[i]);
        }

        AddWithShorterForms(names, metadata.Type);

        return names;
    }

    /// <summary>
    /// Gets a name and its shorter forms, which Orchard Core tries after it: <c>Content__Blog</c>, then <c>Content</c>.
    /// </summary>
    /// <param name="name">The name.</param>
    internal static List<string> GetTemplateNames(string name)
    {
        var names = new List<string>();

        AddWithShorterForms(names, name);

        return names;
    }

    private static void AddWithShorterForms(List<string> names, string shapeType)
    {
        while (!string.IsNullOrEmpty(shapeType))
        {
            names.Add(shapeType);
            var cut = shapeType.LastIndexOf("__", StringComparison.Ordinal);
            shapeType = cut > 0 ? shapeType[..cut] : null;
        }
    }

    private async Task<IHtmlContent> RenderWithoutAsync(string hidden, DisplayContext displayContext)
    {
        var themeBindings = await GetThemeBindingsAsync();
        var resolvers = displayContext.ServiceProvider?.GetServices<IShapeBindingResolver>().ToList() ?? [this];

        foreach (var name in GetNextTemplates(hidden, displayContext.Value))
        {
            // As Orchard Core does for each name: the resolvers first, this one included, then the theme's own templates.
            foreach (var resolver in resolvers)
            {
                if (await resolver.GetShapeBindingAsync(name) is { BindingAsync: not null } binding)
                {
                    return await binding.BindingAsync(displayContext);
                }
            }

            if (themeBindings.TryGetValue(name, out var themeBinding) && themeBinding.BindingAsync is not null)
            {
                return await themeBinding.BindingAsync(displayContext);
            }
        }

        // Left out around something, such as a wrapper: that stays.
        return displayContext.Value?.Metadata.ChildContent ?? HtmlString.Empty;
    }

    private async Task<IDictionary<string, ShapeBinding>> GetThemeBindingsAsync()
    {
        if (_themeShapeTable is null)
        {
            var theme = await _themeManager.GetThemeAsync();
            _themeShapeTable = await _shapeTableManager.GetShapeTableAsync(theme?.Id);
        }

        return _themeShapeTable.Bindings;
    }
}
