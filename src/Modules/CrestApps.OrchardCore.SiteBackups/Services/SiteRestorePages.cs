using CrestApps.OrchardCore.SiteBackups.Models;
using CrestApps.OrchardCore.SiteBackups.ViewModels;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.SiteBackups.Services;

/// <summary>
/// Describes the restores of a site for its pages.
/// </summary>
public sealed class SiteRestorePages
{
    // Payment providers list what happened for about a month.
    private static readonly TimeSpan _longAgo = TimeSpan.FromDays(30);

    private readonly ISiteRestoreService _service;
    private readonly ISiteRestoreTarget _target;
    private readonly SiteBackupText _text;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="SiteRestorePages"/> class.
    /// </summary>
    /// <param name="service">The restores.</param>
    /// <param name="target">Knows what is left to do.</param>
    /// <param name="text">The texts.</param>
    /// <param name="clock">The clock.</param>
    public SiteRestorePages(ISiteRestoreService service, ISiteRestoreTarget target, SiteBackupText text, IClock clock)
    {
        _service = service;
        _target = target;
        _text = text;
        _clock = clock;
    }

    /// <summary>
    /// Describes how the restores of a site stand.
    /// </summary>
    /// <param name="siteId">The site.</param>
    /// <param name="hasCatchUpFailed">Whether the site couldn't find out what happened.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The state.</returns>
    public async Task<SiteRestoreStateViewModel> DescribeAsync(string siteId, bool hasCatchUpFailed, CancellationToken cancellationToken)
    {
        var state = await _service.GetStateAsync(siteId, cancellationToken);
        var target = await _target.GetStateAsync(siteId, cancellationToken);
        var failed = state.Open is null && state.Newest?.Error is not null ? state.Newest : null;

        return new SiteRestoreStateViewModel
        {
            SiteId = siteId,
            Open = state.Open is { Kind: not SiteRestoreKind.Drill } open ? open : null,
            Progress = state.Open is null ? null : _text.Describe(state.Open.Stage).Value,
            Failed = failed,
            Problem = failed is null ? null : _text.Describe(failed.Error).Value,
            Target = target,
            IsLongAgo = target?.HeldSinceUtc < _clock.UtcNow - _longAgo,
            HasCatchUpFailed = hasCatchUpFailed,
        };
    }
}
