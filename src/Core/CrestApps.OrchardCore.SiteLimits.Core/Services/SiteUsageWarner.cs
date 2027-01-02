using CrestApps.OrchardCore.SiteLimits.Core.Models;
using CrestApps.OrchardCore.SiteLimits.Models;
using CrestApps.OrchardCore.SiteLimits.Services;
using OrchardCore.Documents;

namespace CrestApps.OrchardCore.SiteLimits.Core.Services;

/// <summary>
/// Warns once when 80%, 95% and all of a limit is used. A level that was left, as at the start of a month, is warned of again.
/// </summary>
public sealed class SiteUsageWarner
{
    private readonly ISiteLimitService _limits;
    private readonly IEnumerable<ISiteUsageMeter> _meters;
    private readonly IEnumerable<ISiteUsageWarningSender> _senders;
    private readonly IDocumentManager<SiteUsageWarnings> _documents;

    /// <summary>
    /// Initializes a new instance of the <see cref="SiteUsageWarner"/> class.
    /// </summary>
    /// <param name="limits">The limits of the site.</param>
    /// <param name="meters">What the site counts.</param>
    /// <param name="senders">Who is told.</param>
    /// <param name="documents">What was told before.</param>
    public SiteUsageWarner(
        ISiteLimitService limits,
        IEnumerable<ISiteUsageMeter> meters,
        IEnumerable<ISiteUsageWarningSender> senders,
        IDocumentManager<SiteUsageWarnings> documents)
    {
        _limits = limits;
        _meters = meters;
        _senders = senders;
        _documents = documents;
    }

    /// <summary>
    /// Looks at every limit once.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many warnings were sent.</returns>
    public async Task<int> RunAsync(CancellationToken cancellationToken = default)
    {
        var usages = (await _limits.MeasureAllAsync(cancellationToken)).Where(usage => usage.Limit is not null && usage.Used is not null).ToArray();
        var told = (await _documents.GetOrCreateImmutableAsync()).Levels;
        var changed = usages.Where(usage => usage.Level != told.GetValueOrDefault(usage.Kind)).ToArray();

        if (changed.Length == 0)
        {
            return 0;
        }

        var sent = 0;

        foreach (var usage in changed.Where(usage => usage.Level > told.GetValueOrDefault(usage.Kind)))
        {
            var meter = _meters.First(candidate => string.Equals(candidate.Kind, usage.Kind, StringComparison.OrdinalIgnoreCase));

            foreach (var sender in _senders)
            {
                await sender.SendAsync(usage, meter, cancellationToken);
            }

            sent++;
        }

        var document = await _documents.GetOrCreateMutableAsync();

        foreach (var usage in changed)
        {
            document.Levels[usage.Kind] = usage.Level;
        }

        await _documents.UpdateAsync(document);

        return sent;
    }
}
