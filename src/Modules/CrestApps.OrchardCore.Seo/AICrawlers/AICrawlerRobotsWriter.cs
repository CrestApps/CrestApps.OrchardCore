using CrestApps.OrchardCore.Seo.Models;
using OrchardCore.Seo;

namespace CrestApps.OrchardCore.Seo.AICrawlers;

/// <summary>
/// Adds the rules of the AI crawler settings to the <c>robots.txt</c> file Orchard Core builds.
/// </summary>
internal static class AICrawlerRobotsWriter
{
    private const string AllowDirective = "Allow";
    private const string DisallowDirective = "Disallow";
    private const string ContentSignalDirective = "Content-Signal";

    /// <summary>
    /// Adds the rules: <c>Disallow: /</c> to the group of each crawler asked not to read the site, and
    /// <c>Allow: /</c> to the group of each crawler allowed to read it.
    /// </summary>
    /// <param name="builder">The builder of <c>robots.txt</c>, holding the rules of the other handlers.</param>
    /// <param name="settings">The AI crawler settings. Nothing is added when they choose no policy.</param>
    /// <param name="crawlers">The known AI crawlers.</param>
    /// <param name="adminPath">The path of the admin, which allowed crawlers are kept out of.</param>
    /// <remarks>
    /// A crawler with a group of its own follows only that group, so the rules of the <c>User-agent: *</c> group are
    /// repeated in the group of each allowed crawler.
    /// </remarks>
    public static void Write(RobotsBuilder builder, AICrawlerSettings settings, IEnumerable<AICrawler> crawlers, string adminPath)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(crawlers);

        var (allowed, disallowed) = GetGroups(settings, crawlers);
        var signals = settings.WriteContentSignals
            ? GetContentSignals(settings)
            : null;
        var inheritedRules = GetInheritedRules(builder);

        foreach (var userAgent in disallowed)
        {
            builder.ForUserAgent(userAgent).Disallow("/");
        }

        foreach (var userAgent in allowed)
        {
            var group = builder.ForUserAgent(userAgent)
                .Allow("/")
                .Disallow(adminPath);

            foreach (var rule in inheritedRules)
            {
                group.AddRule(rule.Name, rule.Value);
            }

            if (!string.IsNullOrEmpty(signals))
            {
                group.AddRule(ContentSignalDirective, signals);
            }
        }

        if (!string.IsNullOrEmpty(signals))
        {
            builder.ForAllUserAgents().AddRule(ContentSignalDirective, signals);
        }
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
    /// Gets the <c>Allow</c> and <c>Disallow</c> rules of the <c>User-agent: *</c> group. <c>Disallow: /</c> is left
    /// out: the site allows these crawlers, whatever it asks of the others. So is an empty rule, which changes nothing.
    /// </summary>
    private static List<RobotsRule> GetInheritedRules(RobotsBuilder builder)
        => builder.Groups
            .Where(group => group.UserAgent == RobotsBuilder.AllUserAgents)
            .SelectMany(group => group.Rules)
            .Where(rule => rule.Name is AllowDirective or DisallowDirective &&
                rule.Value.Length > 0 &&
                !(rule.Name == DisallowDirective && rule.Value == "/"))
            .ToList();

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
