using System.Text.Encodings.Web;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Storage;
using Microsoft.AspNetCore.Html;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Descriptors;
using OrchardCore.DisplayManagement.Implementation;
using OrchardCore.DisplayManagement.Theming;
using OrchardCore.Environment.Cache;
using OrchardCore.Liquid;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Renders the shapes the viewer's theme draft changes with the draft's templates. It runs before Orchard Core's
/// template resolvers, so a drafted template wins over a published one, and a template the draft removes falls back
/// to the theme's own, or to the shape's next template when the theme has none for it. Whatever the draft renders
/// differently is kept out of the cache entries other visitors read.
/// </summary>
internal sealed class ThemeDesignPreviewShapeBindingResolver : IShapeBindingResolver
{
    /// <summary>
    /// The source of the binding that renders a shape without a template the draft removes.
    /// </summary>
    internal const string RemovedBindingSource = "ThemeDraft/Removed";

    private readonly ThemeDesignPreview _preview;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ILiquidTemplateManager _liquidTemplateManager;
    private readonly IThemeManager _themeManager;
    private readonly IShapeTableManager _shapeTableManager;
    private readonly ICacheScopeManager _cacheScopeManager;
    private readonly HtmlEncoder _htmlEncoder;

    private ThemeDesignScope? _scope;
    private ShapeTable _themeShapeTable;

    public ThemeDesignPreviewShapeBindingResolver(
        ThemeDesignPreview preview,
        IHttpContextAccessor httpContextAccessor,
        ILiquidTemplateManager liquidTemplateManager,
        IThemeManager themeManager,
        IShapeTableManager shapeTableManager,
        ICacheScopeManager cacheScopeManager,
        HtmlEncoder htmlEncoder)
    {
        _preview = preview;
        _httpContextAccessor = httpContextAccessor;
        _liquidTemplateManager = liquidTemplateManager;
        _themeManager = themeManager;
        _shapeTableManager = shapeTableManager;
        _cacheScopeManager = cacheScopeManager;
        _htmlEncoder = htmlEncoder;
    }

    public async Task<ShapeBinding> GetShapeBindingAsync(string shapeType)
    {
        // Called for every alternate of every shape, so the draft and the side of the site are worked out once.
        var draft = await _preview.GetDraftAsync();

        if (draft is null || draft.Templates.Count == 0)
        {
            return null;
        }

        _scope ??= AdminAttribute.IsApplied(_httpContextAccessor.HttpContext) ? ThemeDesignScope.Admin : ThemeDesignScope.Site;

        var template = draft.FindTemplate(_scope.Value, shapeType);

        if (template is null)
        {
            return null;
        }

        if (!template.Removed)
        {
            var content = template.Content;

            return new ShapeBinding
            {
                BindingName = shapeType,
                BindingSource = $"ThemeDraft/{shapeType}.liquid",
                BindingAsync = displayContext =>
                {
                    KeepOutOfSharedCache(draft);

                    return _liquidTemplateManager.RenderHtmlContentAsync(content, _htmlEncoder, displayContext.Value);
                },
            };
        }

        // The draft removes the published template: show what the theme renders without it.
        var themeBindings = await GetThemeBindingsAsync();

        if (themeBindings.TryGetValue(shapeType, out var themeBinding))
        {
            return new ShapeBinding
            {
                BindingName = themeBinding.BindingName,
                BindingSource = themeBinding.BindingSource,
                BindingAsync = displayContext =>
                {
                    KeepOutOfSharedCache(draft);

                    return themeBinding.BindingAsync is null
                        ? Task.FromResult(displayContext.Value?.Metadata.ChildContent ?? HtmlString.Empty)
                        : themeBinding.BindingAsync(displayContext);
                },
            };
        }

        // The theme has no template of its own for it. Leaving it to the other resolvers would render the published
        // template the draft removes, so the shape is rendered with its next template here, as it will be once the draft
        // is published.
        return new ShapeBinding
        {
            BindingName = shapeType,
            BindingSource = RemovedBindingSource,
            BindingAsync = displayContext =>
            {
                KeepOutOfSharedCache(draft);

                return RenderWithoutAsync(shapeType, displayContext);
            },
        };
    }

    /// <summary>
    /// Gets the templates Orchard Core tries after <paramref name="removed"/> for a shape, in its order: the shape's
    /// alternates, the last one first, then its type and the shorter forms of the type.
    /// </summary>
    /// <param name="removed">The shape type or alternate whose template the draft removes.</param>
    /// <param name="shape">The shape that is rendered.</param>
    internal static List<string> GetNextTemplates(string removed, IShape shape)
    {
        var names = new List<string>();

        if (shape?.Metadata is { } metadata)
        {
            for (var i = metadata.Alternates.Count - 1; i >= 0; i--)
            {
                names.Add(metadata.Alternates[i]);
            }

            AddWithShorterForms(names, metadata.Type);
        }

        var index = names.FindIndex(name => string.Equals(name, removed, StringComparison.OrdinalIgnoreCase));

        // Not a template of the shape itself, such as a wrapper around it: only its own shorter forms come after it.
        if (index < 0)
        {
            names.Clear();
            AddWithShorterForms(names, removed);
            index = 0;
        }

        return names
            .Skip(index + 1)
            .Where(name => !string.Equals(name, removed, StringComparison.OrdinalIgnoreCase))
            .ToList();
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

    // A cache block or a cached shape around the shape would keep what the draft renders under the key every visitor
    // reads. With the viewer as a cache context it is kept for the designer alone, and the draft's tag drops it when the
    // draft changes. Nothing happens when no cache block is open.
    private void KeepOutOfSharedCache(ThemeDesignDraft draft)
    {
        _cacheScopeManager.AddContexts("user");
        _cacheScopeManager.AddDependencies(ThemeDesignDraftStore.GetCacheTag(draft.UserId));
    }

    private async Task<IHtmlContent> RenderWithoutAsync(string removed, DisplayContext displayContext)
    {
        var themeBindings = await GetThemeBindingsAsync();
        var resolvers = displayContext.ServiceProvider?.GetServices<IShapeBindingResolver>().ToList() ?? [this];

        foreach (var name in GetNextTemplates(removed, displayContext.Value))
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

        return HtmlString.Empty;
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
