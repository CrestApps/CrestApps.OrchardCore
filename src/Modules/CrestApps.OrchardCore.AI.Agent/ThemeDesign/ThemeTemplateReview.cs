using System.Text.RegularExpressions;
using CrestApps.OrchardCore.ThemeDesigner.Services;

namespace CrestApps.OrchardCore.AI.Agent.ThemeDesign;

/// <summary>
/// Spots, in a template the AI saved, the mistakes that make a theme look broken although the template is valid:
/// a layout that no longer loads the theme's own stylesheets and scripts, and styling written inline instead of in
/// the stylesheet.
/// </summary>
internal static partial class ThemeTemplateReview
{
    [GeneratedRegex(@"<(?:img|svg|picture|video|audio|iframe|input|button|select|textarea|canvas|hr)\b", RegexOptions.IgnoreCase)]
    private static partial Regex VisibleTagPattern();

    [GeneratedRegex("<[^>]*>")]
    private static partial Regex TagPattern();

    /// <summary>
    /// The number of inline style attributes above which a template is told to move them into the stylesheet.
    /// </summary>
    public const int MaxInlineStyles = 3;

    /// <summary>
    /// Gets whether a template renders the page layout: <c>Layout</c> or one of its alternates.
    /// </summary>
    /// <param name="name">The template name.</param>
    public static bool IsLayout(string name)
        => string.Equals(name, "Layout", StringComparison.OrdinalIgnoreCase) ||
            (name?.StartsWith("Layout_", StringComparison.OrdinalIgnoreCase) ?? false);

    /// <summary>
    /// Gets the stylesheet and script tags of a Liquid or Razor template, such as
    /// <c>{% style name: "theblogtheme" %}</c> or <c>&lt;script asp-name="theblogtheme"&gt;</c>. Tags without a name,
    /// or with a name worked out in code, are left out.
    /// </summary>
    /// <param name="template">The template's source.</param>
    public static IReadOnlyList<ThemeResourceTag> GetResourceTags(string template)
        => ThemeResourceTags.Get(template);

    /// <summary>
    /// Gets the names of the resources a Liquid or Razor template asks the resource manager for.
    /// </summary>
    /// <param name="template">The template's source.</param>
    public static IReadOnlyList<string> GetResourceNames(string template)
        => GetResourceTags(template)
            .Select(tag => tag.Name)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

    /// <summary>
    /// Gets the resources the theme's own layout loads that <paramref name="layout"/> leaves out. A right-to-left
    /// variant, such as <c>bootstrap-rtl</c>, is not missed while the layout loads the resource it replaces.
    /// </summary>
    /// <param name="themeLayout">The source of the theme's own layout.</param>
    /// <param name="layout">The layout the AI saved.</param>
    public static IReadOnlyList<string> GetDroppedResources(string themeLayout, string layout)
        => ThemeResourceTags.GetDropped(themeLayout, layout);

    /// <summary>
    /// Gets the resources <paramref name="template"/> asks for by name that nothing defines. The resource manager fails
    /// the whole page for such a name, so the template must not be saved.
    /// </summary>
    /// <param name="template">The template's Liquid source.</param>
    /// <param name="isDefined">Whether a module, a theme or the site's resources define the tag's name.</param>
    public static IReadOnlyList<ThemeResourceTag> GetUndefinedResources(string template, Func<ThemeResourceTag, bool> isDefined)
        => ThemeResourceTags.GetUndefined(template, isDefined);

    /// <summary>
    /// Gets which of <paramref name="resources"/> the theme's own layout creates in code, such as a stylesheet whose
    /// address depends on the site's settings. A Liquid layout can't load them, so it can't stand in for that layout.
    /// </summary>
    /// <param name="themeLayout">The source of the theme's own layout.</param>
    /// <param name="resources">The names of resources of the theme's layout.</param>
    /// <param name="isDefined">Whether a module, a theme or the site's resources define the tag's name.</param>
    public static IReadOnlyList<string> GetResourcesMadeInCode(string themeLayout, IEnumerable<string> resources, Func<ThemeResourceTag, bool> isDefined)
    {
        var tags = GetResourceTags(themeLayout);

        return resources
            .Where(name => !tags
                .Where(tag => string.Equals(tag.Name, name, StringComparison.OrdinalIgnoreCase))
                .Any(tag => tag.HasStaticSource || isDefined(tag)))
            .ToArray();
    }

    /// <summary>
    /// Gets the Liquid tag that loads <paramref name="resource"/> the way the theme's own layout does: its own tag when
    /// that layout is Liquid, or the Liquid equivalent of a Razor tag.
    /// </summary>
    /// <param name="themeLayout">The source of the theme's own layout.</param>
    /// <param name="resource">The resource name.</param>
    public static string GetLiquidTag(string themeLayout, string resource)
    {
        if (ThemeResourceTags.FindLiquidMarkup(themeLayout, resource) is { } markup)
        {
            return markup;
        }

        var tag = GetResourceTags(themeLayout)
            .FirstOrDefault(tag => string.Equals(tag.Name, resource, StringComparison.OrdinalIgnoreCase));

        if (tag is null)
        {
            return $"{{% style name: \"{resource}\" %}}";
        }

        // A theme layout that names its own file defines the resource there, so the Liquid tag must name it too.
        var source = tag.HasStaticSource ? $", src: \"{tag.Source}\"" : string.Empty;

        return tag.IsScript
            ? $"{{% script name: \"{resource}\"{source}, at: \"Foot\" %}}"
            : $"{{% style name: \"{resource}\"{source} %}}";
    }

    /// <summary>
    /// The size under which the site's own stylesheets can't carry a new theme, in bytes.
    /// </summary>
    public const int MinNewThemeStylesheetBytes = 3000;

    /// <summary>
    /// Gets whether a layout builds a new theme: it leaves out stylesheets or scripts the theme's own layout
    /// loads.
    /// </summary>
    /// <param name="themeLayout">The source of the theme's own layout.</param>
    /// <param name="layout">The profile's layout.</param>
    public static bool IsNewTheme(string themeLayout, string layout)
        => !string.IsNullOrEmpty(layout) && GetDroppedResources(themeLayout, layout).Count > 0;

    /// <summary>
    /// Builds the to-do list a preview of a new theme returns: the parts of the page the theme still draws and a
    /// stylesheet too small to style the page.
    /// </summary>
    /// <param name="rendered">The templates that drew the page.</param>
    /// <param name="siteStylesheetBytes">The size of the site's own stylesheets on the page.</param>
    public static IReadOnlyList<string> GetNewThemeAdvice(IEnumerable<(string Name, string Source)> rendered, long siteStylesheetBytes)
    {
        var advice = new List<string>();

        var themeDrawn = GetDrawnByTheme(rendered);

        if (themeDrawn.Count > 0)
        {
            advice.Add("These parts of the page are still drawn by the theme's own templates, with its markup and class names: " +
                string.Join(", ", themeDrawn) +
                ". Replace the ones that show content or the old look (banners, lists, item pages) under exactly these names, with your own markup and classes.");
        }

        if (siteStylesheetBytes < MinNewThemeStylesheetBytes)
        {
            advice.Add($"The site's own stylesheets on this page add up to {siteStylesheetBytes:N0} bytes, too little to style a new theme, so most of the page keeps Bootstrap's defaults. Write the complete stylesheet: base text and colors, header and menu (also collapsed on phones), the hero, the cards, the item page, buttons, forms, the pager, the footer and @media rules for phones.");
        }

        return advice;
    }

    /// <summary>
    /// Leaves out the templates nobody has to replace in a new theme: the ones code draws, the ones that show nothing on the
    /// page, such as one that only sets its title, and with a starter design the ones of modules, which its stylesheet styles.
    /// </summary>
    /// <param name="preview">The page.</param>
    /// <param name="isOfTheme">Whether a source is a file of a theme, or <see langword="null"/> without a starter design.</param>
    public static IEnumerable<(string Name, string Source)> FindTemplatesToReplace(ThemePagePreview preview, Func<string, bool> isOfTheme)
        => preview.RenderedTemplates
            .Where(template => !template.IsDrawnByCode && IsVisible(template, preview.BodyMarkup))
            .Where(template => isOfTheme is null || template.Source is null || isOfTheme(template.Source))
            .Select(template => (template.Name, template.Source));

    private static bool IsVisible(ThemeRenderedTemplate template, string markup)
    {
        if (string.IsNullOrEmpty(markup))
        {
            return true;
        }

        var start = $"<!--{template.Id}-->";

        // The same number marks everything a template drew.
        for (var from = markup.IndexOf(start, StringComparison.Ordinal); from >= 0; from = markup.IndexOf(start, from, StringComparison.Ordinal))
        {
            from += start.Length;
            var to = markup.IndexOf($"<!--/{template.Id}-->", from, StringComparison.Ordinal);
            var drawn = to < 0 ? markup[from..] : markup[from..to];

            if (VisibleTagPattern().IsMatch(drawn) || !string.IsNullOrWhiteSpace(TagPattern().Replace(drawn, string.Empty).Replace("&nbsp;", string.Empty, StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Gets the templates of a page that neither the profile nor the site replaced, with where each one comes from.
    /// </summary>
    /// <param name="rendered">The templates that drew the page.</param>
    public static IReadOnlyList<string> GetDrawnByTheme(IEnumerable<(string Name, string Source)> rendered)
        => rendered
            .Where(template => template.Source is not (ThemeRenderedTemplate.ProfileSource or ThemeRenderedTemplate.SiteSource))
            .Where(template => !IsLayout(template.Name))
            .Select(template => $"{template.Name} ({template.Source})")
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

    /// <summary>
    /// Finds a value of HTML that a template prints as text, so visitors read its tags.
    /// </summary>
    /// <param name="template">The template's Liquid source.</param>
    /// <returns>The value as the template writes it, or <see langword="null"/> when there is none.</returns>
    public static string FindEscapedHtml(string template)
    {
        template = TextAreaPattern().Replace(LiquidCommentPattern().Replace(template ?? string.Empty, string.Empty), string.Empty);

        var names = HtmlAssignPattern().Matches(template)
            .Where(assign => !HtmlFilterPattern().IsMatch(assign.Groups["filters"].Value))
            .Select(assign => assign.Groups["name"].Value)
            .ToHashSet(StringComparer.Ordinal);

        return OutputPattern().Matches(template)
            .Where(output => output.Groups["value"].Value.EndsWith(".Html", StringComparison.Ordinal) || names.Contains(output.Groups["value"].Value))
            .FirstOrDefault(output => !HtmlFilterPattern().IsMatch(output.Groups["filters"].Value) && !IsInTag(template, output.Index))?.Groups["value"].Value;
    }

    // The value of an attribute has to be printed as text.
    private static bool IsInTag(string template, int index)
        => index > 0 && template.LastIndexOf('<', index - 1) > template.LastIndexOf('>', index - 1);

    /// <summary>
    /// Finds a rule that makes a part wider than the page. <c>100vw</c> counts the scrollbar, which the page doesn't have to
    /// itself, so a part of that width makes every page scroll sideways.
    /// </summary>
    /// <param name="stylesheet">The stylesheet.</param>
    /// <returns>The selector of the rule, or <see langword="null"/> when there is none.</returns>
    public static string FindSidewaysScroll(string stylesheet)
    {
        stylesheet = CssCommentPattern().Replace(stylesheet ?? string.Empty, string.Empty);

        return CutOverflowPattern().IsMatch(stylesheet)
            ? null
            : CssRulePattern().Matches(stylesheet)
                .FirstOrDefault(rule => !StaysInPagePattern().IsMatch(rule.Groups[2].Value) && FullWidthPattern().Matches(rule.Groups[2].Value).Any(declaration => !declaration.Value.Contains("min(", StringComparison.OrdinalIgnoreCase)))
                ?.Groups[1].Value.Trim();
    }

    /// <summary>
    /// Says how to draw a part from edge to edge in place of a rule <see cref="FindSidewaysScroll"/> found.
    /// </summary>
    /// <param name="stylesheet">The name of the stylesheet.</param>
    /// <param name="selector">The selector of the rule.</param>
    public static string DescribeSidewaysScroll(string stylesheet, string selector)
        => $"The rule '{selector}' of the stylesheet '{stylesheet}' makes the page scroll sideways: 100vw and 50vw count the scrollbar. Draw a hero from the Header zone, which is as wide as the page, and give any other part the class full-width of the design guide.";

    /// <summary>
    /// Finds what keeps a template of the menu from working. The three of them share the markup of one item: <c>Menu</c>
    /// writes the list, <c>MenuItem</c> the list item, and <c>MenuItemLink</c> only the link in it.
    /// </summary>
    /// <param name="name">The template name.</param>
    /// <param name="template">The template's Liquid source.</param>
    /// <returns>The mistake, or <see langword="null"/> when there is none.</returns>
    public static string FindMenuMistake(string name, string template)
    {
        name = name?.Trim() ?? string.Empty;
        template = LiquidCommentPattern().Replace(template ?? string.Empty, string.Empty);

        if (name.StartsWith("MenuItemLink", StringComparison.OrdinalIgnoreCase))
        {
            return ListItemPattern().IsMatch(template)
                ? "it has an <li>. MenuItem writes the <li> and draws this template inside it, so this one is only the <a>."
                : null;
        }

        if (!name.Equals("MenuItem", StringComparison.OrdinalIgnoreCase) && !name.StartsWith("MenuItem__", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var becomesLink = template.Contains("MenuItemLink", StringComparison.OrdinalIgnoreCase);

        if (RendersItselfPattern().IsMatch(template) && !becomesLink)
        {
            return "it renders Model without making it a MenuItemLink first, so it draws itself again without end.";
        }

        // One for a single kind of item, such as a heading, may have none.
        if (!becomesLink && name.Equals("MenuItem", StringComparison.OrdinalIgnoreCase) && !AnchorPattern().IsMatch(template))
        {
            return "it draws no link.";
        }

        return EmptyListItemPattern().IsMatch(template)
                ? "it closes its <li> before it draws the link, so the list has an empty item and the link is outside of it."
                : null;
    }

    /// <summary>
    /// Counts the inline <c>style</c> attributes in a template.
    /// </summary>
    /// <param name="template">The template's source.</param>
    public static int CountInlineStyles(string template)
        => string.IsNullOrEmpty(template) ? 0 : InlineStylePattern().Count(template);

    [GeneratedRegex(@"\{%-?\s*comment\s*-?%\}.*?\{%-?\s*endcomment\s*-?%\}|<!--.*?-->", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex LiquidCommentPattern();

    [GeneratedRegex(@"\{%-?\s*assign\s+(?<name>\w+)\s*=\s*[^|%\s]+\.Html\b(?<filters>[^%]*)%\}")]
    private static partial Regex HtmlAssignPattern();

    [GeneratedRegex(@"\{\{-?\s*(?<value>[\w.\[\]""'-]*\w)\s*(?<filters>\|[^}]*)?-?\}\}")]
    private static partial Regex OutputPattern();

    // What prints HTML as HTML, or makes text of it.
    [GeneratedRegex(@"\|\s*(?:raw|liquid|strip_html|escape|shape_render|size)\b", RegexOptions.IgnoreCase)]
    private static partial Regex HtmlFilterPattern();

    [GeneratedRegex(@"/\*.*?\*/", RegexOptions.Singleline)]
    private static partial Regex CssCommentPattern();

    [GeneratedRegex(@"<textarea\b.*?</textarea>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex TextAreaPattern();

    // A part that is fixed to the screen adds nothing to the page, and one with a width in percent at most fits its parent.
    [GeneratedRegex(@"position\s*:\s*fixed|max-(?:width|inline-size)\s*:\s*[\d.]+%", RegexOptions.IgnoreCase)]
    private static partial Regex StaysInPagePattern();

    [GeneratedRegex(@"([^{};]+)\{([^{}]*)\}")]
    private static partial Regex CssRulePattern();

    // Only the page itself: a card often cuts what is too wide for it.
    [GeneratedRegex(@"(?<![\w.#-])(?:html|body|:root)\s*(?:,[^{}]*)?\{[^{}]*overflow(?:-x)?\s*:\s*(?:hidden|clip)", RegexOptions.IgnoreCase)]
    private static partial Regex CutOverflowPattern();

    [GeneratedRegex(@"(?<![\w-])(?:(?:min-)?(?:width|inline-size)\s*:(?![^;]*calc\(\s*100[sdl]?vw\s*-)[^;]*100[sdl]?vw|(?:margin(?:-left|-right|-inline(?:-start|-end)?)?|left|right|inset(?:-inline(?:-start|-end)?)?)\s*:[^;]*(?:100|50)[sdl]?vw)", RegexOptions.IgnoreCase)]
    private static partial Regex FullWidthPattern();

    [GeneratedRegex(@"<li\b", RegexOptions.IgnoreCase)]
    private static partial Regex ListItemPattern();

    // A separator is empty on purpose.
    [GeneratedRegex(@"<li\b(?![^>]*(?:divider|separator|presentation))[^>]*>(?:\s|\{%[^%]*%\})*</li>", RegexOptions.IgnoreCase)]
    private static partial Regex EmptyListItemPattern();

    [GeneratedRegex(@"<a\b|\{%-?\s*a\b", RegexOptions.IgnoreCase)]
    private static partial Regex AnchorPattern();

    [GeneratedRegex(@"\{\{-?\s*Model\s*\|\s*shape_render\b", RegexOptions.IgnoreCase)]
    private static partial Regex RendersItselfPattern();

    [GeneratedRegex(@"\sstyle\s*=\s*[""']", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex InlineStylePattern();
}
