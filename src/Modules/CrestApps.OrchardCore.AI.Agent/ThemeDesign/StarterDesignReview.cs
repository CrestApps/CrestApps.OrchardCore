using System.Text.RegularExpressions;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.SiteResources.Models;
using CrestApps.OrchardCore.ThemeDesigner.Models;
using CrestApps.OrchardCore.ThemeDesigner.Services;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.AI.Agent.ThemeDesign;

/// <summary>
/// Finds the rules of a stylesheet that take a starter design apart: that hide its parts, or paint them in colors nobody
/// checked against each other. The values of the design change its colors everywhere at once, and keep them readable.
/// </summary>
internal static partial class StarterDesignReview
{
    /// <summary>
    /// The argument that says the person asked for what the values can't do.
    /// </summary>
    public const string ChangesDesignArgument = "changesDesign";

    private const int MaxNamed = 5;

    private static readonly HashSet<string> _noPaint = new(StringComparer.OrdinalIgnoreCase) { "0", "none", "transparent", "inherit", "initial", "unset", "revert" };

    /// <summary>
    /// Checks a call of saveSiteResource before anything is saved.
    /// </summary>
    /// <param name="arguments">The arguments of the call.</param>
    /// <param name="profileManager">The service that manages the profiles.</param>
    /// <param name="designManager">The service that knows the starter designs.</param>
    /// <returns>Why the stylesheet should not be saved, or <see langword="null"/>.</returns>
    public static async Task<string> FindProblemAsync(AIFunctionArguments arguments, IThemeProfileManager profileManager, IThemeStarterDesignManager designManager)
    {
        if (!arguments.TryGetFirstString("name", out var name) ||
            !arguments.TryGetFirstString("content", out var content) ||
            (arguments.TryGetFirst<bool>(ChangesDesignArgument, out var changesDesign) && changesDesign) ||
            await profileManager.GetCurrentAsync() is not { StarterDesign: { } starter } profile)
        {
            return null;
        }

        var existing = new ThemeProfileContent(profile.Items).FindResource(name)?.Resource;

        if (existing is null ? arguments.TryGetFirstString("type", out var type) && !type.Equals(nameof(SiteResourceType.Stylesheet), StringComparison.OrdinalIgnoreCase) && !type.Equals("css", StringComparison.OrdinalIgnoreCase) : existing.Type != SiteResourceType.Stylesheet)
        {
            return null;
        }

        if (arguments.TryGetFirstString("target", out var target)
            ? target.Equals(nameof(SiteResourceTarget.Admin), StringComparison.OrdinalIgnoreCase)
            : existing?.Target == SiteResourceTarget.Admin)
        {
            return null;
        }

        var (hidden, painted) = Find(content, existing?.Content, GetStylesheet(profile));

        if (hidden.Count + painted.Count == 0)
        {
            return null;
        }

        var design = await designManager.FindAsync(starter.Name);
        var values = design?.Parameters
            .Where(parameter => parameter.Type is ThemeStarterDesignParameterType.Color or ThemeStarterDesignParameterType.Boolean)
            .Select(parameter => $"{parameter.Name} ({parameter.Label})") ?? [];

        return $"Nothing was saved, because this stylesheet takes the design '{design?.DisplayName ?? starter.Name}' apart.{Describe("It hides", hidden)}{Describe("It sets colors, borders or shadows of", painted)} " +
            $"Change colors with applyStarterDesign and only the values that change: it keeps every text and button readable. The values are {string.Join(", ", values)}. " +
            $"A text the design should not show is a value too: leave it empty. Take these rules out, and save the rest if the job needs it. Only when the person asked for something the values can't do, save it again with {ChangesDesignArgument} true, and give each background you set a text color that can be read on it.";

        static string Describe(string what, List<string> selectors)
            => selectors.Count == 0 ? string.Empty : $" {what} {string.Join(", ", selectors.Take(MaxNamed))}{(selectors.Count > MaxNamed ? $" and {selectors.Count - MaxNamed} more" : string.Empty)}.";
    }

    /// <summary>
    /// Finds the parts of a design that got another background and not a text color to go with it.
    /// </summary>
    /// <param name="stylesheet">The CSS.</param>
    /// <param name="profile">The profile it is in.</param>
    /// <returns>The selectors.</returns>
    public static string[] FindUnreadable(string stylesheet, ThemeProfile profile)
    {
        if (profile?.StarterDesign is null || GetStylesheet(profile) is not { Length: > 0 } design || design == stylesheet)
        {
            return [];
        }

        var classes = GetClasses(design);

        return StylesheetReader.Read(stylesheet)
            .Where(declaration => IsOwnPart(declaration.Selector, classes))
            .GroupBy(declaration => (declaration.Rule, declaration.Selector))
            .Where(rule => rule.Any(declaration => declaration.Property is "background" or "background-color" && !_noPaint.Contains(GetValue(declaration))) && !rule.Any(declaration => declaration.Property == "color"))
            .Select(rule => rule.Key.Selector)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>
    /// Finds what a stylesheet does to the parts of a design, other than what it did before.
    /// </summary>
    /// <param name="stylesheet">The CSS.</param>
    /// <param name="before">The CSS it replaces, or <see langword="null"/>.</param>
    /// <param name="design">The design's own CSS.</param>
    /// <returns>The selectors of what it hides and of what it paints.</returns>
    internal static (List<string> Hidden, List<string> Painted) Find(string stylesheet, string before, string design)
    {
        if (string.IsNullOrEmpty(design))
        {
            return ([], []);
        }

        var classes = GetClasses(design);
        var known = StylesheetReader.Read(before).Select(declaration => (declaration.Selector, declaration.Property, declaration.Value)).ToHashSet();
        var hidden = new List<string>();
        var painted = new List<string>();

        foreach (var declaration in StylesheetReader.Read(stylesheet))
        {
            var found = Hides(declaration) ? hidden : Paints(declaration) ? painted : null;

            if (found is not null &&
                !found.Contains(declaration.Selector) &&
                IsOwnPart(declaration.Selector, classes) &&
                !known.Contains((declaration.Selector, declaration.Property, declaration.Value)))
            {
                found.Add(declaration.Selector);
            }
        }

        return (hidden, painted);
    }

    private static string GetStylesheet(ThemeProfile profile)
        => string.Join('\n', profile.Items
            .Where(item => item.Kind == ThemeProfileItemKinds.Stylesheet && profile.StarterDesign.Items.ContainsKey(ThemeProfileContent.GetKey(item.Kind, item.Name)))
            .Select(item => item.Resource?.Content));

    private static HashSet<string> GetClasses(string design)
        => StylesheetReader.Read(design)
            .SelectMany(declaration => ClassPattern().Matches(declaration.Selector).Select(match => match.Value))
            .ToHashSet(StringComparer.Ordinal);

    private static bool Hides(StylesheetDeclaration declaration)
        => (declaration.Property, GetValue(declaration).ToLowerInvariant()) is ("display", "none") or ("visibility", "hidden" or "collapse") or ("opacity", "0" or "0%");

    private static bool Paints(StylesheetDeclaration declaration)
    {
        var value = GetValue(declaration);

        if (declaration.Property.StartsWith("--", StringComparison.Ordinal))
        {
            return (declaration.Property.StartsWith("--sd-", StringComparison.Ordinal) || declaration.Property.StartsWith("--bs-", StringComparison.Ordinal)) &&
                !NoColorPattern().IsMatch(declaration.Property) &&
                ColorPattern().IsMatch(value);
        }

        return declaration.Property switch
        {
            "color" or "background" or "background-color" or "background-image" or "fill" or "stroke" => true,
            "box-shadow" => !_noPaint.Contains(value),
            _ => BorderPattern().IsMatch(declaration.Property) && !_noPaint.Contains(value),
        };
    }

    private static string GetValue(StylesheetDeclaration declaration)
        => ImportantPattern().Replace(declaration.Value, string.Empty).Trim();

    // A part someone added has a class or an ID the design doesn't know. Everything else is the design's own, plain
    // elements included: they are all over it.
    private static bool IsOwnPart(string selector, HashSet<string> classes)
    {
        if (GeneratedContentPattern().IsMatch(selector))
        {
            return false;
        }

        var plain = StatePattern().Replace(NotPattern().Replace(selector, string.Empty), " ").Trim();
        var subject = CombinatorPattern().Split(plain)[^1];
        var ofSubject = NamePattern().Matches(subject);

        return (ofSubject.Count > 0 ? ofSubject : NamePattern().Matches(plain)).All(name => classes.Contains(name.Value));
    }

    [GeneratedRegex(@"\.-?[_a-zA-Z][\w-]*")]
    private static partial Regex ClassPattern();

    [GeneratedRegex(@"[.#]-?[_a-zA-Z][\w-]*")]
    private static partial Regex NamePattern();

    [GeneratedRegex(@"::?(?:before|after)\b", RegexOptions.IgnoreCase)]
    private static partial Regex GeneratedContentPattern();

    [GeneratedRegex(@":not\([^()]*(?:\([^()]*\)[^()]*)*\)", RegexOptions.IgnoreCase)]
    private static partial Regex NotPattern();

    [GeneratedRegex(@"::?(?!is\b|where\b)[a-zA-Z-]+(?:\([^()]*\))?|:(?:is|where)|[(),]|\[[^\]]*\]", RegexOptions.IgnoreCase)]
    private static partial Regex StatePattern();

    [GeneratedRegex(@"\s*[>+~]\s*|\s+")]
    private static partial Regex CombinatorPattern();

    [GeneratedRegex(@"^(?:border|outline)(?:-(?:top|right|bottom|left|block|inline)(?:-(?:start|end))?)?(?:-color)?$")]
    private static partial Regex BorderPattern();

    [GeneratedRegex("font|weight|size|width|radius|padding|margin|gap|spacing|opacity|duration|transform")]
    private static partial Regex NoColorPattern();

    [GeneratedRegex(@"^(?:#|(?:rgb|hsl|hwb|lab|lch|oklab|oklch|color|color-mix|light-dark|linear-gradient|radial-gradient)a?\(|var\(|[a-z]+$|\d+\s*,\s*\d+\s*,\s*\d+$)", RegexOptions.IgnoreCase)]
    private static partial Regex ColorPattern();

    [GeneratedRegex(@"\s*!\s*important\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex ImportantPattern();
}
