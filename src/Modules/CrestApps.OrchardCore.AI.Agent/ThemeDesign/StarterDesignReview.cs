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

    /// <summary>
    /// What to do instead of changing the stylesheet of the design.
    /// </summary>
    private const string InsteadOfItsStylesheet = "Colors, fonts, texts and contact details are values: change them with applyStarterDesign and only the values that change. CSS for something the design lacks goes in a second stylesheet named 'site-design-more', with only the new rules. To put back what is missing of the design, call applyStarterDesign for it again.";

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
            await profileManager.GetCurrentAsync() is not { StarterDesign: { } starter } profile)
        {
            return null;
        }

        var changesDesign = ChangesDesign(arguments);
        var hasContent = arguments.TryGetFirstString("content", out var content);

        if (IsOfDesign(profile, ThemeProfileItemKinds.Stylesheet, name))
        {
            var own = new ThemeProfileContent(profile.Items).FindResource(name)?.Resource?.Content;

            if (!changesDesign)
            {
                return $"Nothing was saved: '{name}' is the stylesheet of the starter design, and every page needs all of it. {InsteadOfItsStylesheet}";
            }

            if (hasContent && !ThemeStarterDesignParts.AreKept(own, content))
            {
                return $"Nothing was saved: this would replace the stylesheet of the starter design with one that has few of its rules, and its pages would show without a design. {InsteadOfItsStylesheet} To change a rule of the design itself, read '{name}' with getSiteResource and send all of it with your change. For a look without this design, work in another profile.";
            }
        }

        if (!hasContent || changesDesign)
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
    /// Checks a call of saveShapeTemplate before anything is saved: a template of the design is changed and not replaced, and one
    /// that wins over it uses its parts.
    /// </summary>
    /// <param name="arguments">The arguments of the call.</param>
    /// <param name="profile">The profile the user works on, or <see langword="null"/>.</param>
    /// <param name="kind">The kind of the template.</param>
    /// <param name="name">The name of the template.</param>
    /// <param name="content">The Liquid.</param>
    /// <returns>Why the template should not be saved, or <see langword="null"/>.</returns>
    public static string FindTemplateProblem(AIFunctionArguments arguments, ThemeProfile profile, string kind, string name, string content)
    {
        if (profile?.StarterDesign is null || kind != ThemeProfileItemKinds.SiteTemplate || ChangesDesign(arguments))
        {
            return null;
        }

        name = name.Trim();

        const string onlyWhenAsked = $"Only when the user asked for markup the design doesn't have, save it again with {ChangesDesignArgument} true.";

        if (IsOfDesign(profile, kind, name))
        {
            return ThemeStarterDesignParts.AreKept(new ThemeProfileContent(profile.Items).Find(kind, name)?.Content, content)
                ? null
                : $"Nothing was saved: '{name}' is a template of the starter design, and this one has few of its parts, so the page would lose its design and the texts of its values. Texts, contact details and what the home page shows are values: change them with applyStarterDesign. To change the markup, read the template with getShapeTemplate and send all of it with your change. {onlyWhenAsked}";
        }

        // Such as Content__Drink, which wins over the Content of the design, and Blog__ListPart over its ListPart.
        var general = name.Contains("__", StringComparison.Ordinal)
            ? new[] { name[..name.IndexOf("__", StringComparison.Ordinal)], name[(name.LastIndexOf("__", StringComparison.Ordinal) + 2)..] }.FirstOrDefault(other => IsOfDesign(profile, kind, other))
            : null;

        return general is null || ThemeStarterDesignParts.HasAny(content)
            ? null
            : $"Nothing was saved: the starter design draws this with its template '{general}', which shows the fields of any content type. Yours would take its place there and has none of the design's class names, which start with sd-, so it would show without a design. Leave it out when the page looks right without it, or start from '{general}', which getShapeTemplate returns. {onlyWhenAsked}";
    }

    /// <summary>
    /// Checks whether an item may be taken out of the profile.
    /// </summary>
    /// <param name="arguments">The arguments of the call.</param>
    /// <param name="profile">The profile the user works on, or <see langword="null"/>.</param>
    /// <param name="kind">The kind of the item.</param>
    /// <param name="name">The name of the item.</param>
    /// <returns>Why it should stay, or <see langword="null"/>.</returns>
    public static string FindRemovalProblem(AIFunctionArguments arguments, ThemeProfile profile, string kind, string name)
        => ChangesDesign(arguments) || !IsOfDesign(profile, kind, name)
            ? null
            : $"Nothing was removed: '{name}' is a part of the starter design, and pages would show without a design. To put it back as the design makes it, call applyStarterDesign with existingItems replace. For another look, apply another design. Only when the user asked for exactly this to go, call again with {ChangesDesignArgument} true.";

    /// <summary>
    /// Gets whether a starter design made an item of a profile.
    /// </summary>
    /// <param name="profile">The profile, or <see langword="null"/>.</param>
    /// <param name="kind">The kind of the item.</param>
    /// <param name="name">The name of the item.</param>
    public static bool IsOfDesign(ThemeProfile profile, string kind, string name)
        => profile?.StarterDesign?.Items?.Keys.Contains(ThemeProfileContent.GetKey(kind, name.Trim()), StringComparer.OrdinalIgnoreCase) == true;

    private static bool ChangesDesign(AIFunctionArguments arguments)
        => arguments.TryGetFirst<bool>(ChangesDesignArgument, out var changesDesign) && changesDesign;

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
