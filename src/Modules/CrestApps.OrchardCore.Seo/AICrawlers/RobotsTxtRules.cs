namespace CrestApps.OrchardCore.Seo.AICrawlers;

/// <summary>
/// Reads the groups of a <c>robots.txt</c> text as RFC 9309 defines them: one or more <c>User-agent</c> lines followed
/// by their <c>Allow</c> and <c>Disallow</c> rules.
/// </summary>
internal sealed class RobotsTxtRules
{
    private RobotsTxtRules(IReadOnlyList<string> allAgentRules, IReadOnlySet<string> namedUserAgents)
    {
        AllAgentRules = allAgentRules;
        NamedUserAgents = namedUserAgents;
    }

    /// <summary>
    /// Gets the rules every robot follows: those of the <c>User-agent: *</c> groups, and rules written before any
    /// <c>User-agent</c> line, such as Orchard Core's admin rule when "allow all web robots" is off. Each is a line
    /// such as <c>Disallow: /members</c>, without duplicates.
    /// </summary>
    public IReadOnlyList<string> AllAgentRules { get; }

    /// <summary>
    /// Gets the user agents that have a group of their own, other than <c>*</c>.
    /// </summary>
    public IReadOnlySet<string> NamedUserAgents { get; }

    /// <summary>
    /// Reads a <c>robots.txt</c> text.
    /// </summary>
    /// <param name="robotsTxt">The text.</param>
    /// <returns>Its rules.</returns>
    public static RobotsTxtRules Parse(string robotsTxt)
    {
        var rules = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var named = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // The agents of the group being read; null before the first User-agent line.
        List<string> agents = null;
        var readingAgents = false;

        foreach (var rawLine in (robotsTxt ?? string.Empty).Split('\n'))
        {
            var line = StripComment(rawLine);
            var separator = line.IndexOf(':');

            if (separator <= 0)
            {
                continue;
            }

            var field = line[..separator].Trim();
            var value = line[(separator + 1)..].Trim();

            if (field.Equals("User-agent", StringComparison.OrdinalIgnoreCase))
            {
                // User-agent lines that follow a rule start a new group.
                if (!readingAgents)
                {
                    agents = [];
                    readingAgents = true;
                }

                agents.Add(value);

                if (value != "*" && value.Length > 0)
                {
                    named.Add(value);
                }

                continue;
            }

            readingAgents = false;

            var isAllow = field.Equals("Allow", StringComparison.OrdinalIgnoreCase);

            if (!isAllow && !field.Equals("Disallow", StringComparison.OrdinalIgnoreCase))
            {
                // Sitemap, Crawl-delay and other lines are not rules of a group.
                continue;
            }

            // An empty Disallow allows everything, which the AI groups already state with "Allow: /".
            if (value.Length == 0 || (agents is not null && !agents.Contains("*")))
            {
                continue;
            }

            var normalized = $"{(isAllow ? "Allow" : "Disallow")}: {value}";

            if (seen.Add(normalized))
            {
                rules.Add(normalized);
            }
        }

        return new RobotsTxtRules(rules, named);
    }

    private static string StripComment(string line)
    {
        var comment = line.IndexOf('#');

        return (comment >= 0 ? line[..comment] : line).Trim();
    }
}
