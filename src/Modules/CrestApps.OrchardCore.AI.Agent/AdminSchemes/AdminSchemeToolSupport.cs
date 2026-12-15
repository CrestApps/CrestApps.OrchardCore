using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.AI.Agent.AdminSchemes;

/// <summary>
/// What the admin color scheme tools share. The schemes are read through The Admin Theme's export step and written
/// through its <c>AdminSchemes</c> recipe step, so this module needs no reference to the theme: the step checks the
/// colors, fonts and scales the way the scheme editor does.
/// </summary>
internal static partial class AdminSchemeToolSupport
{
    /// <summary>
    /// The name of the deployment step type that exports every scheme and the default one.
    /// </summary>
    public const string DeploymentStepType = "AdminSchemesDeploymentStep";

    /// <summary>
    /// The name of the recipe step that adds or replaces schemes and sets the default one.
    /// </summary>
    public const string RecipeStepName = "AdminSchemes";

    /// <summary>
    /// The property of an exported scheme that holds its name.
    /// </summary>
    public const string NameKey = "Name";

    /// <summary>
    /// The schemes The Admin Theme starts with. Changing them is allowed, but a new scheme is the safer way to try colors.
    /// </summary>
    public static readonly HashSet<string> BuiltInIds = new(StringComparer.Ordinal) { "gray", "blue", "ocean", "forest", "plum", "sunset", "graphite" };

    /// <summary>
    /// Reads every scheme and the id of the default one.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <returns>The schemes and the default id, or <see langword="null"/> when the export step is not available.</returns>
    public static async Task<(List<JsonObject> Schemes, string DefaultId)?> ReadAsync(IServiceProvider services)
    {
        var steps = await DeploymentPlanRunner.RunStepAsync(services, DeploymentStepType);

        if (steps is null)
        {
            return null;
        }

        var step = steps.FirstOrDefault(step => string.Equals(step["name"]?.GetValue<string>(), RecipeStepName, StringComparison.OrdinalIgnoreCase));
        var schemes = (step?["Schemes"] as JsonArray ?? []).OfType<JsonObject>().ToList();
        var defaultId = step?["DefaultSchemeId"]?.GetValue<string>();

        // With no stored default, The Admin Theme uses Gray, then the first scheme.
        if (string.IsNullOrEmpty(defaultId) || !schemes.Any(scheme => IdOf(scheme) == defaultId))
        {
            defaultId = schemes.Any(scheme => IdOf(scheme) == "gray") ? "gray" : schemes.Select(IdOf).FirstOrDefault();
        }

        return (schemes, defaultId);
    }

    /// <summary>
    /// Gets the id of an exported scheme.
    /// </summary>
    /// <param name="scheme">The exported scheme.</param>
    /// <returns>The id.</returns>
    public static string IdOf(JsonObject scheme)
        => scheme["ItemId"]?.GetValue<string>();

    /// <summary>
    /// Finds a scheme by its id, or by its name when no id matches.
    /// </summary>
    /// <param name="schemes">The schemes.</param>
    /// <param name="idOrName">The id or name.</param>
    /// <returns>The scheme, or <see langword="null"/>.</returns>
    public static JsonObject Find(IEnumerable<JsonObject> schemes, string idOrName)
    {
        if (string.IsNullOrWhiteSpace(idOrName))
        {
            return null;
        }

        var key = idOrName.Trim();

        return schemes.FirstOrDefault(scheme => string.Equals(IdOf(scheme), key, StringComparison.OrdinalIgnoreCase))
            ?? schemes.FirstOrDefault(scheme => string.Equals(scheme[NameKey]?.GetValue<string>(), key, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Makes a new scheme id from a name: lowercase letters, digits and dashes, starting with a letter, and not taken.
    /// </summary>
    /// <param name="name">The name of the scheme.</param>
    /// <param name="taken">The ids already used.</param>
    /// <returns>The id.</returns>
    public static string NewId(string name, ISet<string> taken)
    {
        var slug = NonIdCharacters().Replace((name ?? string.Empty).Trim().ToLowerInvariant(), "-").Trim('-');

        if (slug.Length == 0 || !char.IsAsciiLetterLower(slug[0]))
        {
            slug = ("scheme-" + slug).TrimEnd('-');
        }

        slug = slug.Length > 56 ? slug[..56].TrimEnd('-') : slug;

        var id = slug;

        for (var number = 2; taken.Contains(id); number++)
        {
            id = $"{slug}-{number}";
        }

        return id;
    }

    /// <summary>
    /// Writes a color as lowercase <c>#rrggbb</c>, or returns <see langword="null"/> when it isn't a <c>#rgb</c> or
    /// <c>#rrggbb</c> color.
    /// </summary>
    /// <param name="value">The color.</param>
    /// <returns>The color, or <see langword="null"/>.</returns>
    public static string NormalizeColor(string value)
    {
        var color = value?.Trim().ToLowerInvariant();

        if (color is null || !HexColor().IsMatch(color))
        {
            return null;
        }

        return color.Length == 4
            ? $"#{color[1]}{color[1]}{color[2]}{color[2]}{color[3]}{color[3]}"
            : color;
    }

    /// <summary>
    /// Describes a scheme for the model.
    /// </summary>
    /// <param name="scheme">The exported scheme.</param>
    /// <param name="defaultId">The id of the default scheme.</param>
    /// <returns>The description.</returns>
    public static object Describe(JsonObject scheme, string defaultId)
    {
        var id = IdOf(scheme);

        return new
        {
            id,
            name = scheme[NameKey]?.GetValue<string>(),
            isDefault = id == defaultId,
            builtIn = BuiltInIds.Contains(id),
            primary = scheme["Primary"]?.GetValue<string>(),
            deep = scheme["Deep"]?.GetValue<string>(),
            ink = scheme["Ink"]?.GetValue<string>(),
            accent = scheme["Accent"]?.GetValue<string>(),
            lightMenu = scheme["LightMenu"]?.GetValue<bool>() ?? false,
            fontFamily = scheme["FontFamily"]?.GetValue<string>(),
            headingFontFamily = scheme["HeadingFontFamily"]?.GetValue<string>(),
        };
    }

    /// <summary>
    /// Gets the address of the Schemes page.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <returns>The address.</returns>
    public static string SchemesPath(IServiceProvider services)
        => AgentToolLinks.GetAdminPath(services, "TheAdmin", "Schemes", "Index");

    [GeneratedRegex("^#(?:[0-9a-f]{3}|[0-9a-f]{6})$")]
    private static partial Regex HexColor();

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NonIdCharacters();
}
