using System.Text;
using CrestApps.OrchardCore.Seo.Models;

namespace CrestApps.OrchardCore.Seo.AICrawlers;

/// <summary>
/// Writes the <c>robots.txt</c> groups of the AI crawler settings.
/// </summary>
internal static class AICrawlerRobotsWriter
{
    /// <summary>
    /// The comment written before the groups, so a reader of <c>robots.txt</c> knows where they come from.
    /// </summary>
    public const string Header = "# AI crawlers (Robots settings)";

    /// <summary>
    /// Writes the groups: one for the crawlers asked not to read the site, and one for the crawlers allowed to read it.
    /// </summary>
    /// <param name="settings">The AI crawler settings.</param>
    /// <param name="crawlers">The known AI crawlers.</param>
    /// <param name="inheritedRules">
    /// The rules every robot follows, such as <c>Disallow: /Admin</c> and the rules of Orchard Core's <c>User-agent: *</c>
    /// group. A crawler with a group of its own follows only that group, so they are repeated in the group of the
    /// allowed crawlers.
    /// </param>
    /// <returns>The text to add to <c>robots.txt</c>, or an empty string when no policy is chosen.</returns>
    public static string Write(AICrawlerSettings settings, IEnumerable<AICrawler> crawlers, IEnumerable<string> inheritedRules)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(crawlers);

        var (allowed, disallowed) = GetGroups(settings, crawlers);

        var signals = settings.WriteContentSignals
            ? GetContentSignals(settings)
            : null;

        if (allowed.Count == 0 && disallowed.Count == 0 && string.IsNullOrEmpty(signals))
        {
            return string.Empty;
        }

        var builder = new StringBuilder();

        builder.Append(Header).Append('\n');

        if (disallowed.Count > 0)
        {
            foreach (var userAgent in disallowed)
            {
                builder.Append("User-agent: ").Append(userAgent).Append('\n');
            }

            builder.Append("Disallow: /").Append('\n');
            builder.Append('\n');
        }

        if (allowed.Count > 0)
        {
            foreach (var userAgent in allowed)
            {
                builder.Append("User-agent: ").Append(userAgent).Append('\n');
            }

            builder.Append("Allow: /").Append('\n');

            foreach (var rule in NormalizeRules(inheritedRules ?? []))
            {
                builder.Append(rule).Append('\n');
            }

            builder.Append('\n');
        }

        if (!string.IsNullOrEmpty(signals))
        {
            builder.Append("User-agent: *").Append('\n');
            builder.Append("Content-Signal: ").Append(signals).Append('\n');
        }

        return builder.ToString().TrimEnd();
    }

    /// <summary>
    /// Gets the user agents the settings write a group for.
    /// </summary>
    /// <param name="settings">The AI crawler settings.</param>
    /// <param name="crawlers">The known AI crawlers.</param>
    /// <returns>The user agents of the allowed group and of the disallowed group.</returns>
    public static (List<string> Allowed, List<string> Disallowed) GetGroups(AICrawlerSettings settings, IEnumerable<AICrawler> crawlers)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(crawlers);

        var allowed = new List<string>();
        var disallowed = new List<string>();

        foreach (var crawler in crawlers.DistinctBy(crawler => crawler.UserAgent, StringComparer.OrdinalIgnoreCase))
        {
            if (!IsValidUserAgent(crawler.UserAgent))
            {
                continue;
            }

            switch (GetPolicy(settings, crawler))
            {
                case AICrawlerPolicy.Allow:
                    allowed.Add(crawler.UserAgent);
                    break;

                case AICrawlerPolicy.Disallow:
                    disallowed.Add(crawler.UserAgent);
                    break;
            }
        }

        return (allowed, disallowed);
    }

    /// <summary>
    /// Gets the policy of a crawler: its own override, or the policy of its purpose.
    /// </summary>
    /// <param name="settings">The AI crawler settings.</param>
    /// <param name="crawler">The crawler.</param>
    /// <returns>The policy.</returns>
    public static AICrawlerPolicy GetPolicy(AICrawlerSettings settings, AICrawler crawler)
    {
        if (settings.Overrides is not null &&
            settings.Overrides.TryGetValue(crawler.UserAgent, out var policy) &&
            policy != AICrawlerPolicy.NoRule)
        {
            return policy;
        }

        return crawler.Purpose switch
        {
            AICrawlerPurpose.Search => settings.SearchPolicy,
            AICrawlerPurpose.UserFetch => settings.UserFetchPolicy,
            AICrawlerPurpose.Training => settings.TrainingPolicy,
            AICrawlerPurpose.UseToken => settings.UseTokenPolicy,
            _ => AICrawlerPolicy.NoRule,
        };
    }

    /// <summary>
    /// Lists the crawlers the site knows and then the ones the site added, without a user agent twice: a known crawler
    /// wins over an added one with the same user agent.
    /// </summary>
    /// <param name="known">The crawlers the site knows.</param>
    /// <param name="custom">The crawlers the site added.</param>
    /// <returns>The crawlers.</returns>
    public static IEnumerable<AICrawler> Combine(IEnumerable<AICrawler> known, IEnumerable<AICrawler> custom)
        => (known ?? [])
            .Concat((custom ?? []).Where(crawler => crawler is not null && Enum.IsDefined(crawler.Purpose)))
            .Where(crawler => IsValidUserAgent(crawler.UserAgent))
            .DistinctBy(crawler => crawler.UserAgent, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Decides whether a user agent token can be written in <c>robots.txt</c> without breaking the file.
    /// </summary>
    /// <param name="userAgent">The user agent token.</param>
    /// <returns><see langword="true"/> when the token is safe.</returns>
    public static bool IsValidUserAgent(string userAgent)
        => !string.IsNullOrWhiteSpace(userAgent) &&
            userAgent != "*" &&
            userAgent.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.');

    /// <summary>
    /// Keeps the <c>Allow</c> and <c>Disallow</c> rules that are safe to write in <c>robots.txt</c>, without
    /// duplicates. <c>Allow: /</c> is left out: the group of the allowed crawlers already starts with it.
    /// </summary>
    /// <param name="rules">The rules, each a line such as <c>Disallow: /members</c>.</param>
    /// <returns>The rules to write.</returns>
    public static IEnumerable<string> NormalizeRules(IEnumerable<string> rules)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var rule in rules)
        {
            var separator = rule?.IndexOf(':') ?? -1;

            if (separator <= 0)
            {
                continue;
            }

            var field = rule[..separator].Trim();
            var value = rule[(separator + 1)..].Trim();
            var directive = field.Equals("Allow", StringComparison.OrdinalIgnoreCase)
                ? "Allow"
                : field.Equals("Disallow", StringComparison.OrdinalIgnoreCase) ? "Disallow" : null;

            if (directive is null ||
                value.Length == 0 ||
                (directive == "Allow" && value == "/") ||
                value.Any(character => char.IsWhiteSpace(character) || char.IsControl(character) || character == '#'))
            {
                continue;
            }

            var normalized = $"{directive}: {value}";

            if (seen.Add(normalized))
            {
                yield return normalized;
            }
        }
    }

    private static string GetContentSignals(AICrawlerSettings settings)
    {
        var signals = new List<string>();

        // AI answers that quote the site use its pages as AI input, whether a search crawler or a person's assistant
        // fetched them.
        var input = settings.SearchPolicy != AICrawlerPolicy.NoRule
            ? settings.SearchPolicy
            : settings.UserFetchPolicy;

        AddSignal(signals, "ai-input", input);
        AddSignal(signals, "ai-train", settings.TrainingPolicy);

        return string.Join(", ", signals);
    }

    private static void AddSignal(List<string> signals, string name, AICrawlerPolicy policy)
    {
        if (policy == AICrawlerPolicy.NoRule)
        {
            return;
        }

        signals.Add($"{name}={(policy == AICrawlerPolicy.Allow ? "yes" : "no")}");
    }
}
