using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.Services;
using Microsoft.Extensions.Options;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.FollowUps.Core.Services;

/// <summary>
/// The registered kinds of follow-up, with the site's settings of each from Settings &gt; Follow-ups.
/// </summary>
public sealed class FollowUpKindCatalog : IFollowUpKindCatalog
{
    private readonly FollowUpKindOptions _options;
    private readonly ISiteService _siteService;

    /// <summary>
    /// Initializes a new instance of the <see cref="FollowUpKindCatalog"/> class.
    /// </summary>
    /// <param name="options">The registered kinds.</param>
    /// <param name="siteService">The site service.</param>
    public FollowUpKindCatalog(IOptions<FollowUpKindOptions> options, ISiteService siteService)
    {
        _options = options.Value;
        _siteService = siteService;
    }

    /// <inheritdoc/>
    public IReadOnlyList<FollowUpKind> List()
        => [.. _options.Kinds.Values.OrderBy(kind => kind.DisplayName?.Value ?? kind.Name, StringComparer.CurrentCultureIgnoreCase)];

    /// <inheritdoc/>
    public FollowUpKind Find(string name)
        => !string.IsNullOrEmpty(name) && _options.Kinds.TryGetValue(name, out var kind) ? kind : null;

    /// <inheritdoc/>
    public async Task<FollowUpKindSettings> GetSettingsAsync(string name, CancellationToken cancellationToken = default)
    {
        if (Find(name) is not { } kind)
        {
            return null;
        }

        var settings = await _siteService.GetSettingsAsync<FollowUpSettings>();

        return Resolve(kind, settings);
    }

    /// <summary>
    /// Gets the settings of a kind in effect: the site's when it saved some, the kind's defaults otherwise.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <param name="settings">The site's follow-up settings, or <see langword="null"/>.</param>
    /// <returns>The settings.</returns>
    public static FollowUpKindSettings Resolve(FollowUpKind kind, FollowUpSettings settings)
    {
        ArgumentNullException.ThrowIfNull(kind);

        var saved = settings?.Kinds?.FirstOrDefault(entry => string.Equals(entry.Key, kind.Name, StringComparison.OrdinalIgnoreCase)).Value;

        if (saved is null)
        {
            return kind.GetDefaultSettings();
        }

        var resolved = saved.Clone();
        resolved.SendWindow ??= new FollowUpSendWindow();

        return resolved;
    }
}
