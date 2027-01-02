using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Html;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Descriptors;
using OrchardCore.DisplayManagement.Implementation;
using OrchardCore.DisplayManagement.Theming;

namespace CrestApps.OrchardCore.ThemeDesigner.Services;

/// <summary>
/// Marks, on the copy of a page the previewer reads, what each template draws, so the designer learns the name a template
/// must take to replace a part of the page. Other pages are left alone.
/// </summary>
internal sealed class ThemeShapeTraceEvents : IShapeDisplayEvents
{
    private readonly ThemeShapeTrace _trace;
    private readonly IThemeManager _themeManager;
    private readonly IShapeTableManager _shapeTableManager;
    private readonly HtmlEncoder _htmlEncoder;

    // One for each shape being rendered, the innermost last. Code can render the shape it draws again under another name,
    // as Orchard Core's pager does, so a shape alone doesn't tell which rendering it is.
    private readonly Stack<Rendering> _renderings = [];
    private readonly List<ThemeRenderedTemplate> _silent = [];

    private int _count;

    public ThemeShapeTraceEvents(
        ThemeShapeTrace trace,
        IThemeManager themeManager,
        IShapeTableManager shapeTableManager,
        HtmlEncoder htmlEncoder)
    {
        _trace = trace;
        _themeManager = themeManager;
        _shapeTableManager = shapeTableManager;
        _htmlEncoder = htmlEncoder;
    }

    public async Task DisplayingAsync(ShapeDisplayContext context)
    {
        if (await _trace.GetIdAsync() is null)
        {
            return;
        }

        _renderings.Push(new Rendering());

        // Orchard Core calls this once it has chosen the template, before it renders it. By the time the shape is
        // displayed its wrappers are gone, and its template may have added alternates.
        context.Shape.Metadata.OnProcessing(async shape =>
        {
            if (_renderings.TryPeek(out var rendering))
            {
                rendering.Template ??= await FindAsync(shape, context.ServiceProvider);
            }
        });
    }

    public async Task DisplayedAsync(ShapeDisplayContext context)
    {
        // A shape that is shown again, or that had its content already, holds the marks of the first time.
        if (await _trace.GetIdAsync() is not { } traceId || !_renderings.TryPeek(out var rendering) || rendering.Template is not { } template)
        {
            return;
        }

        // The content may be a buffer that can be read only once, so it is replaced by what was read.
        using var writer = new StringWriter();
        context.ChildContent?.WriteTo(writer, _htmlEncoder);
        var content = writer.ToString();

        // Templates ask whether a part is empty, and must get the answer they get on the real page.
        if (string.IsNullOrWhiteSpace(content))
        {
            _silent.Add(template);
            context.ChildContent = new HtmlString(content);

            return;
        }

        context.ChildContent = new HtmlString(ThemeShapeMarkers.Wrap(traceId, ++_count, template, content, _silent));
        _silent.Clear();
    }

    public Task DisplayingFinalizedAsync(ShapeDisplayContext context)
    {
        _renderings.TryPop(out _);

        return Task.CompletedTask;
    }

    private async Task<ThemeRenderedTemplate> FindAsync(IShape shape, IServiceProvider serviceProvider)
    {
        var resolvers = serviceProvider.GetServices<IShapeBindingResolver>().ToArray();
        var shapeTable = await _shapeTableManager.GetShapeTableAsync((await _themeManager.GetThemeAsync())?.Id);
        var names = ThemeProfileShapeBindingResolver.GetTemplateNames(shape.Metadata);

        for (var i = 0; i < names.Count; i++)
        {
            if (await FindSourceAsync(names[i], resolvers, shapeTable) is not { } source)
            {
                continue;
            }

            var isDrawnByCode = IsCode(source);

            return new ThemeRenderedTemplate
            {
                Name = names[i],
                Source = source,
                IsDrawnByCode = isDrawnByCode,
                MoreSpecificNames = names.Take(i).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
                ModelProperties = isDrawnByCode ? shape.Properties.Keys.Order(StringComparer.Ordinal).ToArray() : [],
                Wrappers = await FindWrappersAsync(shape, resolvers, shapeTable),
            };
        }

        return null;
    }

    private static async Task<IReadOnlyList<ThemeRenderedWrapper>> FindWrappersAsync(IShape shape, IShapeBindingResolver[] resolvers, ShapeTable shapeTable)
    {
        var wrappers = new List<ThemeRenderedWrapper>();

        foreach (var wrapper in shape.Metadata.Wrappers)
        {
            foreach (var name in ThemeProfileShapeBindingResolver.GetTemplateNames(wrapper))
            {
                if (await FindSourceAsync(name, resolvers, shapeTable) is { } source)
                {
                    wrappers.Add(new ThemeRenderedWrapper { Name = name, Source = source });

                    break;
                }
            }
        }

        return wrappers;
    }

    // As Orchard Core does for each name: the templates people made first, then those of the theme and the modules.
    private static async Task<string> FindSourceAsync(string name, IShapeBindingResolver[] resolvers, ShapeTable shapeTable)
    {
        foreach (var resolver in resolvers)
        {
            if (await resolver.GetShapeBindingAsync(name) is not { } binding)
            {
                continue;
            }

            // The profile leaves this one out, and the theme has none: the next name draws it.
            if (binding.BindingSource == ThemeProfileShapeBindingResolver.HiddenBindingSource)
            {
                return null;
            }

            return Describe(binding.BindingSource);
        }

        return shapeTable.Bindings.TryGetValue(name, out var themeBinding) ? Describe(themeBinding.BindingSource) : null;
    }

    private static string Describe(string source)
        => source switch
        {
            null or "" => "unknown",
            _ when source.StartsWith(ThemeProfileShapeBindingResolver.BindingSourcePrefix, StringComparison.Ordinal) => ThemeRenderedTemplate.ProfileSource,
            _ when source.StartsWith("Templates/", StringComparison.Ordinal) || source.StartsWith("AdminTemplates/", StringComparison.Ordinal) => ThemeRenderedTemplate.SiteSource,
            _ => source,
        };

    private static bool IsCode(string source)
        => source is not (ThemeRenderedTemplate.ProfileSource or ThemeRenderedTemplate.SiteSource) &&
            !source.EndsWith(".liquid", StringComparison.OrdinalIgnoreCase) &&
            !source.EndsWith(".cshtml", StringComparison.OrdinalIgnoreCase);

    private sealed class Rendering
    {
        public ThemeRenderedTemplate Template { get; set; }
    }
}
