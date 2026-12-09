namespace CrestApps.OrchardCore.Subscriptions.Services;

/// <summary>
/// The rule of a plan's Subscription Entitlement part, shared by its editor (<c>SubscriptionEntitlementPartDisplayDriver</c>)
/// and <c>setSubscriptionPlanEntitlements</c>: a plan grants roles the site has, each once, written as the site writes
/// them.
/// </summary>
internal static class SubscriptionEntitlementRules
{
    /// <summary>
    /// Keeps the roles the site has, each once, written as the site writes them.
    /// </summary>
    /// <param name="roleNames">The roles asked for.</param>
    /// <param name="available">The site's roles.</param>
    /// <param name="unknown">The roles asked for that the site doesn't have.</param>
    /// <returns>The roles the plan grants.</returns>
    public static string[] Normalize(IEnumerable<string> roleNames, IEnumerable<string> available, out IReadOnlyList<string> unknown)
    {
        var roles = new List<string>();
        var missing = new List<string>();
        var known = (available ?? []).Where(name => !string.IsNullOrEmpty(name)).ToArray();

        foreach (var name in (roleNames ?? []).Where(name => !string.IsNullOrWhiteSpace(name)).Select(name => name.Trim()))
        {
            var match = known.FirstOrDefault(role => string.Equals(role, name, StringComparison.OrdinalIgnoreCase));

            if (match is null)
            {
                missing.Add(name);
            }
            else if (!roles.Contains(match, StringComparer.OrdinalIgnoreCase))
            {
                roles.Add(match);
            }
        }

        unknown = missing;

        return [.. roles];
    }
}
