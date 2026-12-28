using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Security;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AI.Chat.Services;

/// <summary>
/// Reads the saved rate-limit tiers of <see cref="PromptSecurityOptions"/>. The tier lists start with default tiers, and
/// the site settings are read into the lists they find, so the saved tiers came after the defaults: each save of the
/// settings page added the defaults again, and a default tier an administrator removed came back.
/// </summary>
internal static class PromptSecurityTiers
{
    /// <summary>
    /// Replaces the tiers with the ones the site saved. A list the site never saved keeps the defaults.
    /// </summary>
    /// <param name="site">The site settings.</param>
    /// <param name="settings">The prompt security settings read from them.</param>
    public static void UseSaved(ISite site, PromptSecurityOptions settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (site?.Properties?[nameof(PromptSecurityOptions)] is not JsonObject saved)
        {
            return;
        }

        if (Read(saved, nameof(PromptSecurityOptions.AnonymousMessageRateLimitTiers)) is { } messageTiers)
        {
            settings.AnonymousMessageRateLimitTiers = messageTiers;
        }

        if (Read(saved, nameof(PromptSecurityOptions.AnonymousSessionStartRateLimitTiers)) is { } sessionTiers)
        {
            settings.AnonymousSessionStartRateLimitTiers = sessionTiers;
        }
    }

    // A tier saved more than once, which earlier versions did, is kept once.
    private static List<ChatRateLimitTier> Read(JsonObject saved, string name)
        => saved[name] is JsonArray tiers
            ? [.. tiers
                .Select(tier => tier?.Deserialize<ChatRateLimitTier>(JOptions.Default))
                .Where(tier => tier is not null)
                .DistinctBy(tier => (tier.Limit, tier.Window))]
            : null;
}
