using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Core.Services;

/// <summary>
/// Builds time zone pickers from <see cref="ITimeZoneSelectListProvider"/>, so every editor shows the same zones, with
/// the friendly names the Time Zones feature maps when it is on.
/// </summary>
public static partial class TimeZoneSelectListProviderExtensions
{
    /// <summary>
    /// Builds the options of a time zone picker, with the selected zone marked. A selected zone the provider doesn't list,
    /// such as one saved before the list was narrowed, is listed first so it isn't lost on save.
    /// </summary>
    /// <param name="provider">The time zone list provider.</param>
    /// <param name="selectedTimeZoneId">The selected time zone id, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The options.</returns>
    public static async Task<List<SelectListItem>> GetTimeZoneOptionsAsync(this ITimeZoneSelectListProvider provider, string selectedTimeZoneId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(provider);

        var selected = string.IsNullOrWhiteSpace(selectedTimeZoneId) ? null : selectedTimeZoneId.Trim();
        var options = (await provider.GetTimeZoneSelectListAsync(cancellationToken))
            .Select(zone => new SelectListItem(zone.Value, zone.Key, selected is not null && string.Equals(zone.Key, selected, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        if (selected is not null && !options.Any(option => option.Selected))
        {
            options.Insert(0, new SelectListItem(selected, selected, true));
        }

        return options;
    }

    /// <summary>
    /// Names a time zone for people as the site's time zone menus name it: the friendly name the Time Zones feature maps
    /// to the zone, such as "Eastern Time (US &amp; Canada)", otherwise the system's name without its offset, such as
    /// "Eastern Time (New York)". Never the id, unless the system doesn't know the zone.
    /// </summary>
    /// <param name="provider">The time zone list provider; <see langword="null"/> to use the system's name.</param>
    /// <param name="timeZoneId">The IANA id of the zone.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The name, or <see langword="null"/> for no id.</returns>
    public static async Task<string> GetTimeZoneNameAsync(this ITimeZoneSelectListProvider provider, string timeZoneId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(timeZoneId))
        {
            return null;
        }

        if (provider is not null)
        {
            foreach (var zone in await provider.GetTimeZoneSelectListAsync(cancellationToken))
            {
                // Orchard Core's own list writes the id into the text, such as "(GMT-05:00) America/New_York": only a
                // mapped, friendly name is used.
                if (string.Equals(zone.Key, timeZoneId, StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrWhiteSpace(zone.Value)
                    && !zone.Value.Contains(timeZoneId, StringComparison.OrdinalIgnoreCase))
                {
                    return zone.Value;
                }
            }
        }

        return GetSystemTimeZoneName(timeZoneId);
    }

    /// <summary>
    /// Names a time zone by the system's name without its offset, such as "Eastern Time (New York)" for
    /// <c>America/New_York</c>; the offset changes with daylight saving, so it is left out.
    /// </summary>
    /// <param name="timeZoneId">The IANA or Windows id of the zone.</param>
    /// <returns>The name, the id when the system doesn't know the zone, or <see langword="null"/> for no id.</returns>
    public static string GetSystemTimeZoneName(string timeZoneId)
    {
        if (string.IsNullOrWhiteSpace(timeZoneId))
        {
            return null;
        }

        if (!TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out var zone) || string.IsNullOrWhiteSpace(zone.DisplayName))
        {
            return timeZoneId;
        }

        var name = OffsetPrefix().Replace(zone.DisplayName, string.Empty).Trim();

        return name.Length == 0 ? timeZoneId : name;
    }

    [GeneratedRegex(@"^\((UTC|GMT)[^)]*\)\s*", RegexOptions.CultureInvariant)]
    private static partial Regex OffsetPrefix();
}
