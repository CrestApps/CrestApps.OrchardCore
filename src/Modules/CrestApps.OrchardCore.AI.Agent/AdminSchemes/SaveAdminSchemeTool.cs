using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.AI.Agent.AdminSchemes;

/// <summary>
/// Adds an admin color scheme or changes one, with the checks of the scheme editor. It never changes what everyone
/// sees: it refuses to change the default scheme, and a new scheme is only an option people can pick until someone
/// makes it the default with <c>setDefaultAdminScheme</c>, which asks first.
/// </summary>
public sealed class SaveAdminSchemeTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "saveAdminScheme";

    private static readonly string[] _colorNames = ["primary", "deep", "ink", "accent"];

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "scheme": {
          "type": "string",
          "description": "The id or name of an existing scheme to change. Leave it out to add a new scheme."
        },
        "name": {
          "type": "string",
          "description": "The name people see in the theme menu, such as \"Quantum Core\". Required for a new scheme."
        },
        "primary": {
          "type": "string",
          "description": "The main brand color, as #rrggbb: buttons, links, the current page of the menu, checked boxes and the list toolbar. Required for a new scheme."
        },
        "deep": {
          "type": "string",
          "description": "A dark shade, as #rrggbb, for headings and the top of the menu. Required for a new scheme."
        },
        "ink": {
          "type": "string",
          "description": "The darkest color, as #rrggbb, for the bottom of the menu and the darkest surface. Required for a new scheme."
        },
        "accent": {
          "type": "string",
          "description": "A bright second color, as #rrggbb, for links and highlights on dark surfaces. Required for a new scheme."
        },
        "lightMenu": {
          "type": "boolean",
          "description": "true for a light gray menu with dark text in light mode; false for a menu in the scheme's dark colors."
        },
        "fontFamily": {
          "type": "string",
          "description": "Optional. 'lato', 'system', or font families separated by commas that are installed on the users' devices."
        },
        "headingFontFamily": {
          "type": "string",
          "description": "Optional. The font of headings, in the same form as fontFamily."
        },
        "fontScale": {
          "type": "number",
          "description": "Optional. Text size from 0.875 to 1.125 (1 is the default)."
        },
        "radiusScale": {
          "type": "number",
          "description": "Optional. Corners from 0 (square) to 1.5 (round); 1 is the default."
        },
        "density": {
          "type": "number",
          "description": "Optional. Spacing from 0.75 (compact) to 1.25 (comfortable); 1 is the default."
        }
      },
      "required": [],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Adds an admin color scheme, or changes one that isn't the default, from four #rrggbb colors (primary, deep, ink, accent), with optional fonts, text size, corners and spacing. A new scheme is only an option people can pick from the theme menu; it doesn't change what everyone sees.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>()
    {
        ["Strict"] = false,
    };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, OrchardCorePermissions.ApplyTheme))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        var read = await AdminSchemeToolSupport.ReadAsync(services);

        if (read is null)
        {
            return "Nothing was saved: the admin color schemes cannot be read on this site, so the scheme couldn't be checked.";
        }

        var (schemes, defaultId) = read.Value;
        JsonObject entry;
        var isNew = !arguments.TryGetFirstString("scheme", out var key) || string.IsNullOrWhiteSpace(key);

        if (isNew)
        {
            entry = new JsonObject();
        }
        else
        {
            var existing = AdminSchemeToolSupport.Find(schemes, key);

            if (existing is null)
            {
                return $"Nothing was saved: there is no admin color scheme '{key}'. Leave scheme out to add a new one, or call listAdminSchemes for the ids and names.";
            }

            if (AdminSchemeToolSupport.IdOf(existing) == defaultId)
            {
                return $"Nothing was saved: '{existing[AdminSchemeToolSupport.NameKey]?.GetValue<string>()}' is the default scheme everyone sees. Add the colors as a new scheme instead (leave scheme out); make it the default with setDefaultAdminScheme only if the person asks.";
            }

            entry = existing.DeepClone().AsObject();
        }

        if (arguments.TryGetFirstString("name", out var name) && !string.IsNullOrWhiteSpace(name))
        {
            entry[AdminSchemeToolSupport.NameKey] = name.Trim();
        }

        foreach (var colorName in _colorNames)
        {
            if (!arguments.TryGetFirstString(colorName, out var value) || string.IsNullOrWhiteSpace(value))
            {
                continue;
            }

            var color = AdminSchemeToolSupport.NormalizeColor(value);

            if (color is null)
            {
                return $"Nothing was saved: {colorName} '{value}' is not a #rrggbb color.";
            }

            entry[char.ToUpperInvariant(colorName[0]) + colorName[1..]] = color;
        }

        if (arguments.TryGetFirst<bool>("lightMenu", out var lightMenu))
        {
            entry["LightMenu"] = lightMenu;
        }

        foreach (var (argument, property) in new[] { ("fontFamily", "FontFamily"), ("headingFontFamily", "HeadingFontFamily") })
        {
            if (arguments.TryGetFirstString(argument, out var font) && !string.IsNullOrWhiteSpace(font))
            {
                entry[property] = font.Trim();
            }
        }

        foreach (var (argument, property) in new[] { ("fontScale", "FontScale"), ("radiusScale", "RadiusScale"), ("density", "Density") })
        {
            if (arguments.TryGetFirst<double>(argument, out var number))
            {
                entry[property] = number;
            }
        }

        if (isNew)
        {
            var missing = new[] { AdminSchemeToolSupport.NameKey, "Primary", "Deep", "Ink", "Accent" }
                .Where(property => string.IsNullOrWhiteSpace(entry[property]?.GetValue<string>()))
                .Select(property => char.ToLowerInvariant(property[0]) + property[1..])
                .ToList();

            if (missing.Count > 0)
            {
                return $"Nothing was saved: a new scheme needs {string.Join(", ", missing)}.";
            }

            var taken = schemes.Select(AdminSchemeToolSupport.IdOf).Where(id => id is not null).ToHashSet(StringComparer.Ordinal);
            entry["ItemId"] = AdminSchemeToolSupport.NewId(entry[AdminSchemeToolSupport.NameKey]!.GetValue<string>(), taken);
        }

        var errors = await RecipeStepRunner.RunAsync(services, AdminSchemeToolSupport.RecipeStepName, new JsonObject
        {
            ["name"] = AdminSchemeToolSupport.RecipeStepName,
            ["Schemes"] = new JsonArray(entry),
        });

        if (errors.Count > 0)
        {
            return $"Nothing was saved: {string.Join(" ", errors)}";
        }

        return AgentToolResults.Json(new
        {
            scheme = AdminSchemeToolSupport.Describe(entry, defaultId),
            created = isNew,
            link = AdminSchemeToolSupport.SchemesPath(services),
            message = isNew
                ? "The scheme was added. It is not the default: people can pick it from the theme menu in the top bar, and the default stays as it was."
                : "The scheme was changed. People who picked it see the new colors.",
        });
    }
}
