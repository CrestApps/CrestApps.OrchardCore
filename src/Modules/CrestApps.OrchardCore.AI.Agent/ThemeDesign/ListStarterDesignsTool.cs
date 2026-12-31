using System.Text.Json;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.AI.Agent.ThemeDesign;

/// <summary>
/// Lists the starter designs, what can be changed about them, and which content the home page can show.
/// </summary>
public sealed class ListStarterDesignsTool : ThemeDesignTool
{
    /// <summary>
    /// The tool's name.
    /// </summary>
    public const string TheName = "listStarterDesigns";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {},
      "additionalProperties": false
    }
    """);

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Lists the ready-made starter designs of a whole site: header with a menu that opens on phones, footer, home page, lists, item pages, forms and empty lists, for any content types. Gives the colors, fonts, texts and links each one takes, and the content types a section of the home page can show. Call it before you design a new site or theme, then call applyStarterDesign.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc />
    protected override async ValueTask<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        var manager = services.GetRequiredService<IThemeStarterDesignManager>();
        var designs = await manager.GetDesignsAsync(cancellationToken);
        var current = await GetProfileManager(services).GetCurrentAsync(cancellationToken);

        // The designs share most of what they take, so what is the same everywhere is listed once.
        var shared = designs.Count == 0
            ? []
            : designs[0].Parameters
                .Where(parameter => designs.All(design => design.Parameters.Any(other => IsSame(other, parameter))))
                .Select(parameter => parameter.Name)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

        return Serialize(new
        {
            designs = designs.Select(design => new
            {
                design.Name,
                design.DisplayName,
                design.Description,
                design.BestFor,
                design.MaxSections,
                defaults = design.Parameters
                    .Where(parameter => parameter.Type is ThemeStarterDesignParameterType.Color or ThemeStarterDesignParameterType.Font)
                    .ToDictionary(parameter => parameter.Name, parameter => parameter.Default),
                ownValues = Describe(design.Parameters.Where(parameter => !shared.Contains(parameter.Name))),
            }),
            values = designs.Count == 0 ? null : Describe(designs[0].Parameters.Where(parameter => shared.Contains(parameter.Name))),
            fonts = manager.ListFonts(),
            sectionTypes = await manager.ListSectionTypesAsync(cancellationToken),
            currentProfile = current is null ? null : new { current.Name, starterDesign = current.StarterDesign?.Name, current.StarterDesign?.Settings },
        });
    }

    // A default color or font is each design's own, and is listed with it.
    private static bool IsSame(ThemeStarterDesignParameter first, ThemeStarterDesignParameter second)
        => string.Equals(first.Name, second.Name, StringComparison.OrdinalIgnoreCase) && first.Type == second.Type && first.Hint == second.Hint;

    private static object[] Describe(IEnumerable<ThemeStarterDesignParameter> parameters)
    {
        var described = parameters
            .Select(parameter => (object)new { parameter.Name, parameter.Type, @for = parameter.Hint is null ? parameter.Group : $"{parameter.Group}. {parameter.Hint}", mustBeAnswered = parameter.MustBeAnswered ? true : (bool?)null })
            .ToArray();

        return described.Length == 0 ? null : described;
    }
}
