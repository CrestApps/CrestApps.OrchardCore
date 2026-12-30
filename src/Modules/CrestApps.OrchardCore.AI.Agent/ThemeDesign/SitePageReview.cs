using System.Net;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.ThemeDesigner.Services;

namespace CrestApps.OrchardCore.AI.Agent.ThemeDesign;

/// <summary>
/// Spots, in a page as the site renders it, what makes it look unfinished to a visitor: text and links left over from the
/// theme, a form that goes nowhere, an empty list, a missing heading. It reads the markup only and can't judge the looks.
/// </summary>
internal static partial class SitePageReview
{
    // Text themes and models leave where the site's own belongs.
    private static readonly string[] _placeholders =
    [
        "Lorem ipsum",
        "Your Website",
        "Your Company",
        "Your Business",
        "Your Name Here",
        "Placeholder text",
        "Insert text here",
    ];

    // Asked for as a page, these do something, or aren't part of the site visitors see.
    private static readonly string[] _uncheckedPaths = ["/Login", "/LogOff", "/Logout", "/Users", "/OrchardCore.Users"];

    /// <summary>
    /// Reads a page.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <param name="prefix">The site's own prefix, or an empty text.</param>
    /// <param name="isHome">Whether it is the home page.</param>
    /// <param name="currentYear">The current year.</param>
    /// <param name="adminPrefix">The first segment of the admin's addresses.</param>
    /// <returns>What is wrong with the page, and the addresses on this site it links to or shows.</returns>
    public static SitePageReviewResult Review(ThemePagePreview page, string prefix, bool isHome, int currentYear, string adminPrefix = "Admin")
    {
        ArgumentNullException.ThrowIfNull(page);

        var problems = new List<string>();

        if (page.StatusCode >= 400)
        {
            problems.Add($"The page answers {page.StatusCode}{(string.IsNullOrEmpty(page.Error) ? null : $": {page.Error}")}.");

            return new SitePageReviewResult(problems, []);
        }

        if (!string.IsNullOrEmpty(page.RedirectedTo))
        {
            problems.Add($"The page only redirects to {page.RedirectedTo}.");

            return new SitePageReviewResult(problems, []);
        }

        var markup = CommentPattern().Replace(page.BodyMarkup ?? string.Empty, string.Empty);
        var text = ReadText(markup);

        CheckText(text, currentYear, problems);

        if (!HeadingPattern().IsMatch(markup))
        {
            problems.Add("There is no h1 heading.");
        }

        if (MainPattern().Match(markup) is { Success: true } main &&
            ReadText(main.Groups[1].Value).Length == 0 &&
            !MediaPattern().IsMatch(main.Groups[1].Value))
        {
            problems.Add("The main part of the page is empty.");
        }

        if (isHome && !NavigationPattern().Matches(markup).Any(navigation => LinkPattern().Matches(navigation.Value).Any(link => LeadsToAPage(GetAttribute(link.Groups[1].Value, "href"), prefix))))
        {
            problems.Add("There is no menu with links: no <nav> on the page links to another page of the site.");
        }

        CheckForms(markup, problems);

        return new SitePageReviewResult(problems, ReadLinks(markup, prefix ?? string.Empty, $"/{adminPrefix}", problems));
    }

    /// <summary>
    /// Reads a piece of a page on its own, such as what a widget holds, for text and links that were never made the site's own.
    /// </summary>
    /// <param name="markup">The markup.</param>
    /// <param name="currentYear">The current year.</param>
    /// <returns>What is left over.</returns>
    public static IReadOnlyList<string> FindLeftovers(string markup, int currentYear)
    {
        markup = CommentPattern().Replace(markup ?? string.Empty, string.Empty);

        var leftovers = new List<string>();
        var text = ReadText(markup);
        var dead = LinkPattern().Matches(markup)
            .Where(link => IsDeadLink(link.Groups[1].Value))
            .Select(link => GetLabel(link.Groups[1].Value, link.Groups[2].Value))
            .Distinct(StringComparer.Ordinal)
            .Take(10)
            .ToArray();

        if (FindPlaceholders(text) is { Length: > 0 } placeholders)
        {
            leftovers.Add($"it has the placeholder text {string.Join(", ", placeholders)}.");
        }

        if (FindOldCopyrightYear(text, currentYear) is { } year)
        {
            leftovers.Add($"Its copyright line says {year}.");
        }

        if (dead.Length > 0)
        {
            leftovers.Add($"It has links that go nowhere: {string.Join(", ", dead)}.");
        }

        return leftovers;
    }

    private static string[] FindPlaceholders(string text)
        => _placeholders
            .Where(placeholder => text.Contains(placeholder, StringComparison.OrdinalIgnoreCase))
            .Select(placeholder => $"'{placeholder}'")
            .ToArray();

    private static int? FindOldCopyrightYear(string text, int currentYear)
        => CopyrightPattern().Match(FoundedPattern().Replace(text, string.Empty)) is { Success: true } copyright &&
            YearPattern().Matches(copyright.Value).Select(year => int.Parse(year.ValueSpan)).DefaultIfEmpty(currentYear).Max() is var lastYear &&
            lastYear < currentYear
                ? lastYear
                : null;

    // An anchor without an address isn't a link, and one that opens or closes something has a job.
    private static bool IsLink(string attributes)
        => GetAttribute(attributes, "href") is not null &&
            !attributes.Contains("data-bs-", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(GetAttribute(attributes, "role"), "button", StringComparison.OrdinalIgnoreCase);

    private static bool IsDeadLink(string attributes)
        => IsLink(attributes) &&
            GetAttribute(attributes, "href").Trim() is var href &&
            (href is "" or "#" or "#!" || href.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase));

    private static void CheckText(string text, int currentYear, List<string> problems)
    {
        if (FindPlaceholders(text) is { Length: > 0 } placeholders)
        {
            problems.Add($"Placeholder text is left: {string.Join(", ", placeholders)}.");
        }

        if (FindOldCopyrightYear(text, currentYear) is { } lastYear)
        {
            problems.Add($"The copyright line says {lastYear}. When a template has it, write {{{{ \"now\" | date: \"%Y\" }}}} there for the current year.");
        }

        if (text.Contains("{{", StringComparison.Ordinal) || text.Contains("{%", StringComparison.Ordinal))
        {
            problems.Add("Visitors read Liquid code ({{ or {%) on the page: it is in content that doesn't run Liquid.");
        }

        if (text.Contains("The list is empty", StringComparison.OrdinalIgnoreCase))
        {
            problems.Add("A list on the page is empty. A list shows its published items only: publish them, or put them in this list with listContentItemId.");
        }
    }

    private static void CheckForms(string markup, List<string> problems)
    {
        foreach (Match form in FormPattern().Matches(markup))
        {
            var attributes = form.Groups[1].Value;
            var action = GetAttribute(attributes, "action");
            var name = GetAttribute(attributes, "id") is { Length: > 0 } id ? $"The form '{id}'" : "A form";

            if (string.IsNullOrWhiteSpace(action) || action.StartsWith('#'))
            {
                problems.Add($"{name} goes nowhere: it has no address to send to. addFormToContentItem adds a form that works.");
            }

            if (!SubmitPattern().Matches(form.Groups[2].Value).Any(IsSubmit))
            {
                problems.Add($"{name} has no button that sends it.");
            }
        }
    }

    private static bool IsSubmit(Match element)
    {
        var type = GetAttribute(element.Groups["attributes"].Value, "type");

        // A button sends its form unless it says otherwise; an input doesn't.
        return element.Groups["name"].Value.Equals("button", StringComparison.OrdinalIgnoreCase)
            ? type is null || type.Equals("submit", StringComparison.OrdinalIgnoreCase)
            : type is not null && (type.Equals("submit", StringComparison.OrdinalIgnoreCase) || type.Equals("image", StringComparison.OrdinalIgnoreCase));
    }

    private static List<SitePageLink> ReadLinks(string markup, string prefix, string adminPath, List<string> problems)
    {
        var links = new Dictionary<string, SitePageLink>(StringComparer.OrdinalIgnoreCase);
        var dead = new List<string>();
        var missingAnchors = new List<string>();
        var unresolved = new List<string>();
        var outside = new List<string>();
        var ids = IdPattern().Matches(markup).Select(id => id.Groups[1].Value).ToHashSet(StringComparer.Ordinal);

        foreach (Match link in LinkPattern().Matches(markup))
        {
            var attributes = link.Groups[1].Value;

            if (!IsLink(attributes))
            {
                continue;
            }

            var href = GetAttribute(attributes, "href").Trim();
            var label = GetLabel(attributes, link.Groups[2].Value);

            if (IsDeadLink(attributes))
            {
                dead.Add(label);
            }
            else if (href[0] == '#')
            {
                if (!ids.Contains(Uri.UnescapeDataString(href[1..])))
                {
                    missingAnchors.Add($"{label} ({href})");
                }
            }
            else
            {
                Add(href, isImage: false);
            }
        }

        foreach (Match image in ImagePattern().Matches(markup))
        {
            var source = GetAttribute(image.Groups[1].Value, "src")?.Trim();

            if (string.IsNullOrEmpty(source))
            {
                problems.Add("An image has no address.");
            }
            else
            {
                Add(source, isImage: true);
            }
        }

        AddProblem(dead, "These links go nowhere: {0}. Give each one a real address, or take it out.");
        AddProblem(missingAnchors, "These links point to a place that isn't on the page: {0}.");
        AddProblem(unresolved, "These addresses start with ~/, which only the href filter resolves: {0}. Write {{{{ \"~/about\" | href }}}} in a template.");
        AddProblem(outside, "These addresses leave out the site's own prefix, so they lead to another site: {0}. Use the href filter or display_url.");

        return [.. links.Values];

        void Add(string address, bool isImage)
        {
            if (address.StartsWith("~/", StringComparison.Ordinal))
            {
                unresolved.Add(address);
            }
            else if (address[0] == '/' && !address.StartsWith("//", StringComparison.Ordinal))
            {
                // Read as the browser requests it: /blog/../Admin is the admin, and no page of the blog.
                if (!Uri.TryCreate("http://localhost" + address, UriKind.Absolute, out var uri))
                {
                    return;
                }

                var path = Uri.UnescapeDataString(uri.AbsolutePath);

                if (prefix.Length > 0 && !path.Equals(prefix, StringComparison.OrdinalIgnoreCase) && !path.StartsWith(prefix + "/", StringComparison.OrdinalIgnoreCase))
                {
                    outside.Add(address);
                }
                else if ((isImage || uri.Query.Length == 0) && !_uncheckedPaths.Append(adminPath).Any(skipped => IsUnder(path[prefix.Length..], skipped)))
                {
                    links.TryAdd(uri.PathAndQuery, new SitePageLink(uri.PathAndQuery, path[prefix.Length..], isImage));
                }
            }
        }

        void AddProblem(List<string> values, string format)
        {
            if (values.Count > 0)
            {
                problems.Add(string.Format(format, string.Join(", ", values.Distinct(StringComparer.Ordinal).Take(10))));
            }
        }
    }

    private static bool IsUnder(string path, string parent)
        => path.Equals(parent, StringComparison.OrdinalIgnoreCase) || path.StartsWith(parent + "/", StringComparison.OrdinalIgnoreCase);

    // The site's name in the header usually links to the home page, which doesn't make it a menu.
    private static bool LeadsToAPage(string href, string prefix)
        => !string.IsNullOrWhiteSpace(href) &&
            !href.StartsWith('#') &&
            !href.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase) &&
            !href.Split('?', '#')[0].TrimEnd('/').Equals(prefix ?? string.Empty, StringComparison.OrdinalIgnoreCase);

    private static string GetLabel(string attributes, string content)
    {
        var label = ReadText(content);

        if (label.Length == 0)
        {
            label = GetAttribute(attributes, "aria-label") ?? GetAttribute(attributes, "title") ?? ClassPattern().Match(content).Groups[1].Value;
        }

        return string.IsNullOrWhiteSpace(label) ? "a link without text" : $"'{(label.Length > 60 ? label[..60] : label)}'";
    }

    private static string ReadText(string markup)
        => WhiteSpacePattern().Replace(WebUtility.HtmlDecode(TagPattern().Replace(markup, " ")), " ").Trim();

    private static string GetAttribute(string attributes, string name)
    {
        foreach (Match attribute in AttributePattern().Matches(attributes))
        {
            if (attribute.Groups[1].Value.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return WebUtility.HtmlDecode(attribute.Groups[2].Success ? attribute.Groups[2].Value : attribute.Groups[3].Success ? attribute.Groups[3].Value : attribute.Groups[4].Value);
            }
        }

        return null;
    }

    [GeneratedRegex("<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex CommentPattern();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex TagPattern();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhiteSpacePattern();

    [GeneratedRegex(@"<h1\b", RegexOptions.IgnoreCase)]
    private static partial Regex HeadingPattern();

    [GeneratedRegex(@"<main\b[^>]*>(.*)</main>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex MainPattern();

    [GeneratedRegex(@"<(?:img|picture|iframe|video|form|input)\b", RegexOptions.IgnoreCase)]
    private static partial Regex MediaPattern();

    [GeneratedRegex(@"<nav\b.*?</nav>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex NavigationPattern();

    [GeneratedRegex(@"<form\b([^>]*)>(.*?)</form>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex FormPattern();

    [GeneratedRegex(@"<(?<name>button|input)\b(?<attributes>[^>]*)>", RegexOptions.IgnoreCase)]
    private static partial Regex SubmitPattern();

    [GeneratedRegex(@"<a\b([^>]*)>(.*?)</a>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex LinkPattern();

    [GeneratedRegex(@"<img\b([^>]*)>", RegexOptions.IgnoreCase)]
    private static partial Regex ImagePattern();

    [GeneratedRegex(@"\s(?:id|name)\s*=\s*[""']([^""']+)[""']", RegexOptions.IgnoreCase)]
    private static partial Regex IdPattern();

    [GeneratedRegex(@"class\s*=\s*[""']([^""']+)[""']", RegexOptions.IgnoreCase)]
    private static partial Regex ClassPattern();

    [GeneratedRegex(@"([^\s=""'/>]+)(?:\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s""'>]+)))?")]
    private static partial Regex AttributePattern();

    [GeneratedRegex(@"(?:©|\bcopyright\b).{0,80}", RegexOptions.IgnoreCase)]
    private static partial Regex CopyrightPattern();

    // The year a business opened stays as it is.
    [GeneratedRegex(@"\b(?:since|est\.?|established|founded)(?:\s+in)?\s+(?:19|20)[0-9]{2}\b", RegexOptions.IgnoreCase)]
    private static partial Regex FoundedPattern();

    [GeneratedRegex(@"\b(?:19|20)[0-9]{2}\b")]
    private static partial Regex YearPattern();
}
