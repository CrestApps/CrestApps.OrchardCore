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
    /// <param name="isNewTheme">Whether the page has a layout made here instead of the theme's own, so its menu can only rely on Bootstrap.</param>
    /// <returns>What is wrong with the page, and the addresses on this site it links to or shows.</returns>
    public static SitePageReviewResult Review(ThemePagePreview page, string prefix, bool isHome, int currentYear, string adminPrefix = "Admin", bool isNewTheme = false)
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

        if (EscapedTagPattern().IsMatch(ReadText(CodePattern().Replace(markup, " "))))
        {
            problems.Add("Visitors read HTML tags, such as <p>, on the page: a template prints an HTML field as text. Write {{ item.Content.Drink.Description.Html | raw }} there, with the names of your type and field.");
        }

        CheckRepeatedBanner(markup, problems);

        if (!HeadingPattern().IsMatch(markup))
        {
            problems.Add("There is no h1 heading.");
        }

        var main = MainPattern().Match(markup);

        if (main.Success &&
            ReadText(main.Groups[1].Value).Length == 0 &&
            !MediaPattern().IsMatch(main.Groups[1].Value))
        {
            problems.Add("The main part of the page is empty.");
        }

        if (isHome && !NavigationPattern().Matches(markup).Any(navigation => LinkPattern().Matches(navigation.Value).Any(link => LeadsToAPage(GetAttribute(link.Groups[1].Value, "href"), prefix))))
        {
            problems.Add("There is no menu with links: no <nav> on the page links to another page of the site.");
        }

        if (isHome)
        {
            CheckHome(markup, prefix, problems);
        }

        CheckMenu(markup, page.Scripts, isNewTheme, problems);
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
            .Concat(PromisePattern().Matches(text).Select(match => match.Value.Trim()))
            .Select(placeholder => $"'{placeholder}'")
            .Distinct(StringComparer.OrdinalIgnoreCase)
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
            problems.Add($"Placeholder text is left: {string.Join(", ", placeholders)}. Write the real text there, or take the sentence out when what it announces is on the page or isn't coming.");
        }

        if (FindOldCopyrightYear(text, currentYear) is { } lastYear)
        {
            problems.Add($"The copyright line says {lastYear}. When a template has it, write {{{{ \"now\" | date: \"%Y\" }}}} there for the current year.");
        }

        if (RepeatedLabelPattern().Matches(text).Select(label => label.Groups[1].Value).Distinct(StringComparer.OrdinalIgnoreCase).ToArray() is { Length: > 0 } labels)
        {
            problems.Add($"A label shows twice in a row: {string.Join(", ", labels.Select(label => $"'{label}'"))}. The design or the template writes it already, so take it out of the value or the field.");
        }

        if (text.Contains("{{", StringComparison.Ordinal) || text.Contains("{%", StringComparison.Ordinal))
        {
            problems.Add("Visitors read Liquid code ({{ or {%) on the page: it is in content that doesn't run Liquid.");
        }

        if (text.Contains("The list is empty", StringComparison.OrdinalIgnoreCase))
        {
            problems.Add("A list on the page is empty. Visitors see its published items, and a preview with a profile shows its drafts too. Put the items in this list with listContentItemId, or publish the ones that are in it. When this page isn't meant to list anything, its content type should not have a List part: take it off with removeContentTypePart, and give the page with the list a type of its own.");
        }
    }

    // The banner draws the title, the sentence and the button of a page, and the content often starts with them again.
    private static void CheckRepeatedBanner(string markup, List<string> problems)
    {
        var content = AroundContentPattern().Replace(markup, string.Empty);

        if (BannerTextPattern().Match(content) is not { Success: true } banner ||
            ReadText(banner.Groups[1].Value) is not { Length: >= 15 } sentence)
        {
            return;
        }

        // Only the first link counts as the banner's own when it comes before the next heading.
        var rest = content[(banner.Index + banner.Length)..];
        var untilHeading = NextHeadingPattern().Match(rest) is { Success: true } heading ? rest[..heading.Index] : rest;

        if (!ReadText(rest).Contains(sentence, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var link = LinkPattern().Match(untilHeading);
        var label = link.Success ? ReadText(link.Groups[2].Value) : string.Empty;
        var isLinkRepeated = label.Length > 0 && LinkPattern().Matches(rest).Count(other =>
            ReadText(other.Groups[2].Value).Equals(label, StringComparison.OrdinalIgnoreCase) &&
            GetAttribute(other.Groups[1].Value, "href") == GetAttribute(link.Groups[1].Value, "href")) > 1;

        problems.Add($"The page says the same twice: '{(sentence.Length > 100 ? sentence[..100] : sentence)}'{(isLinkRepeated ? $" and the link '{label}'" : string.Empty)}. " +
            "The banner already has it. Take it out of the content, such as the first widget of the Flow part. When it isn't there, the template draws the fields of the banner twice: render the parts by name in place of {{ Model.Content | shape_render }}.");
    }

    // What a visitor needs first: whose site it is, and where to go next.
    private static void CheckHome(string markup, string prefix, List<string> problems)
    {
        // The banner is often above the main part of the page, so only the menu and the footer don't count.
        var content = AroundContentPattern().Replace(markup, string.Empty);
        var headings = HeadingTextPattern().Matches(markup).Select(heading => ReadText(heading.Groups[1].Value)).Where(text => text.Length > 0).ToArray();

        if (headings.Length > 0 && headings.All(text => text.Equals("Home", StringComparison.OrdinalIgnoreCase) || text.Equals("Homepage", StringComparison.OrdinalIgnoreCase) || text.Equals("Home page", StringComparison.OrdinalIgnoreCase)))
        {
            problems.Add($"The large heading of the home page is only '{headings[0]}'. Give the page a title for visitors, such as the name of the business and what it offers, with a sentence and a button under it. The item in the menu can still be named Home.");
        }

        // The top of a starter design's home page leaves out what the page doesn't have, and looks unfinished then.
        if (HeroPattern().Match(content) is { Success: true } hero)
        {
            var missing = new List<string>();

            if (!hero.Value.Contains("sd-lead", StringComparison.Ordinal))
            {
                missing.Add("sentence under its heading (the Subtitle of the page, or heroText of the design)");
            }

            if (!ButtonPattern().IsMatch(hero.Value))
            {
                missing.Add("button (the Action of the page, or heroLink and heroLinkText of the design)");
            }

            if (missing.Count > 0)
            {
                problems.Add($"The top of the home page has no {string.Join(" and no ", missing)}. Add what is missing: it is the first thing visitors see.");
            }
        }

        if (ReadText(content).Length > 0 &&
            !content.Contains("<form", StringComparison.OrdinalIgnoreCase) &&
            !LinkPattern().Matches(content).Any(link => LeadsToAPage(GetAttribute(link.Groups[1].Value, "href"), prefix)))
        {
            problems.Add("The home page leads nowhere from its content. Give it a button to the page most visitors come for.");
        }
    }

    private static void CheckMenu(string markup, IReadOnlyList<string> scripts, bool isNewTheme, List<string> problems)
    {
        var navigations = string.Join('\n', NavigationPattern().Matches(markup).Select(navigation => navigation.Value));

        if (EmptyListItemPattern().Matches(navigations).Any(item => !SeparatorPattern().IsMatch(item.Groups[1].Value)))
        {
            problems.Add("The menu has an empty list item, so its links are outside of the items the stylesheet styles. MenuItem writes the <li> with the link inside it, and MenuItemLink only the <a>. The design guide has templates that work.");
        }

        var ids = IdPattern().Matches(markup).Select(id => id.Groups[1].Value).ToHashSet(StringComparer.Ordinal);
        var openers = OpeningTagPattern().Matches(markup)
            .Select(tag => tag.Groups[1].Value)
            .Where(attributes => GetAttribute(attributes, "data-bs-toggle") is "collapse" or "offcanvas")
            .Select(attributes => GetAttribute(attributes, "data-bs-target") ?? GetAttribute(attributes, "href"))
            .ToArray();
        var targets = openers
            .Where(target => target is { Length: > 1 } && target[0] == '#')
            .Select(target => target[1..])
            .ToHashSet(StringComparer.Ordinal);

        foreach (var target in targets.Where(target => !ids.Contains(target)))
        {
            problems.Add($"A button opens '#{target}', and nothing on the page has the ID '{target}', so it does nothing. A menu that shows without a template of yours has the ID navbarResponsive.");
        }

        var collapsed = OpeningTagPattern().Matches(markup)
            .Select(tag => tag.Groups[1].Value)
            .Where(attributes => (GetAttribute(attributes, "class") ?? string.Empty).Split(' ') is var classes && classes.Contains("navbar-collapse") && classes.Contains("collapse"))
            .Select(attributes => GetAttribute(attributes, "id") ?? string.Empty)
            .ToArray();

        // A button can also name the menu by its class.
        if (collapsed.Any(id => !targets.Contains(id)) && !openers.Any(target => target?.StartsWith('.') == true))
        {
            problems.Add("The menu is hidden on phones and nothing opens it. Put a button.navbar-toggler before it, with data-bs-toggle=\"collapse\" and data-bs-target with the ID of the menu, as the design guide says.");
        }

        if (collapsed.Length > 0 && !markup.Contains("navbar-expand", StringComparison.Ordinal))
        {
            problems.Add("The menu is hidden on wide screens too: the <nav> around it has no navbar-expand-lg class.");
        }

        // What the theme's own layout loads can hold Bootstrap under any name, or a script of its own that works.
        if (!isNewTheme)
        {
            return;
        }

        if (openers.Length > 0)
        {
            if (!scripts.Any(script => script.Contains("bootstrap", StringComparison.OrdinalIgnoreCase)))
            {
                problems.Add("The menu can't open on phones, because Bootstrap's script isn't on the page. Add {% script name: \"bootstrap\", at: \"Foot\" %} to the Layout.");
            }
        }
        else if (HeaderPattern().Matches(markup).SelectMany(header => MenuButtonPattern().Matches(header.Value)).Any(button => GetAttribute(button.Groups[1].Value, "data-bs-toggle") is null && MenuWordPattern().IsMatch(button.Groups[1].Value)))
        {
            problems.Add("The menu's button relies on a script of its own, and nothing here can see whether it works. Use the header of a starter design, which Bootstrap opens and closes, and take the script out.");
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
                problems.Add($"{name} goes nowhere: it has no address to send to. addFormToContentItem adds a form that works. When a workflow answers this form, put the address of its first activity in the Action of the form's FormPart.");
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

    [GeneratedRegex(@"<section\b[^>]*\bsd-hero\b.*?</section>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex HeroPattern();

    // The name of the next event in a hero can be a link too, and is not the button.
    [GeneratedRegex(@"<a\b[^>]*\bclass=""[^""]*\bbtn\b", RegexOptions.IgnoreCase)]
    private static partial Regex ButtonPattern();

    // Address: Address: 214 Alder Street. A word that is only said twice has no colon after it.
    [GeneratedRegex(@"(?<![\p{L}-])(\p{L}[\p{L}-]{2,20}(?:\s\p{L}{2,20})?)\s*:?\s+\1\s*:", RegexOptions.IgnoreCase)]
    private static partial Regex RepeatedLabelPattern();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhiteSpacePattern();

    // A sentence about a part of the page that is still to be made, such as "The contact form will be added here."
    [GeneratedRegex(@"(?<![^.!?\s])(?:[^.!?]{0,120}?\b(?:will|to)\s+(?:be\s+(?:added|placed|inserted|embedded|shown|displayed)|appear|go)\s+(?:right\s+)?here\b[^.!?]{0,60}[.!?]?|[^.!?]{0,60}?\b(?:text|form|image|photo|picture|map|video|content|copy|description|menu|logo)\s+goes\s+here\b[^.!?]{0,60}[.!?]?|(?:this|here)\s+is\s+(?:a\s+|some\s+)?(?:placeholder|sample|dummy|filler)\s+(?:text|content|copy)\b[^.!?]{0,60}[.!?]?)|\[(?:your|insert|add)\s[^\]]{1,60}\]", RegexOptions.IgnoreCase)]
    private static partial Regex PromisePattern();

    [GeneratedRegex(@"</?(?:p|br|strong|em|b|i|u|ul|ol|li|h[1-6]|div|span|a|blockquote)(?:\s[^<>]*)?/?>", RegexOptions.IgnoreCase)]
    private static partial Regex EscapedTagPattern();

    [GeneratedRegex(@"<(code|pre|kbd|samp|textarea|script|style)\b.*?</\1>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex CodePattern();

    [GeneratedRegex(@"</h1>(?:(?!<(?:h[1-6]|ul|ol|li|dl|table|article)\b|class=""[^""]*\bcard).)*?<p\b[^>]*>(.*?)</p>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex BannerTextPattern();

    [GeneratedRegex(@"<h[1-6]\b", RegexOptions.IgnoreCase)]
    private static partial Regex NextHeadingPattern();

    [GeneratedRegex(@"<h1\b", RegexOptions.IgnoreCase)]
    private static partial Regex HeadingPattern();

    [GeneratedRegex(@"<h1\b[^>]*>(.*?)</h1>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex HeadingTextPattern();

    [GeneratedRegex(@"<li\b([^>]*)>\s*</li>", RegexOptions.IgnoreCase)]
    private static partial Regex EmptyListItemPattern();

    [GeneratedRegex("divider|separator|presentation|aria-hidden", RegexOptions.IgnoreCase)]
    private static partial Regex SeparatorPattern();

    [GeneratedRegex(@"<(nav|footer)\b.*?</\1>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex AroundContentPattern();

    [GeneratedRegex(@"<[a-z][a-z0-9-]*\b([^>]*)>", RegexOptions.IgnoreCase)]
    private static partial Regex OpeningTagPattern();

    [GeneratedRegex(@"<(header|nav)\b.*?</\1>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex HeaderPattern();

    [GeneratedRegex(@"<button\b([^>]*)>", RegexOptions.IgnoreCase)]
    private static partial Regex MenuButtonPattern();

    [GeneratedRegex("menu|nav|burger", RegexOptions.IgnoreCase)]
    private static partial Regex MenuWordPattern();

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
