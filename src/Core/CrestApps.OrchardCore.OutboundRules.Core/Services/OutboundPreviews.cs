using System.Security.Claims;
using CrestApps.OrchardCore.OutboundRules.Core.Indexes;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Services;
using CrestApps.OrchardCore.PhoneNumbers;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using OrchardCore.Modules;
using YesSql;
using IIdGenerator = OrchardCore.Entities.IIdGenerator;

namespace CrestApps.OrchardCore.OutboundRules.Core.Services;

/// <summary>
/// Keeps what the rules say about the contacts of whole campaigns. The contacts are checked in the background, because a
/// campaign can have thousands: <see cref="OutboundPreviewStep"/> does a part of the work every minute.
/// </summary>
public sealed class OutboundPreviews
{
    private const int EraseBatchSize = 20;

    private readonly IEnumerable<IOutboundPreviewSource> _sources;
    private readonly ResumableSteps _steps;
    private readonly IStore _store;
    private readonly IClock _clock;
    private readonly IIdGenerator _idGenerator;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundPreviews"/> class.
    /// </summary>
    /// <param name="sources">The kinds of campaigns.</param>
    /// <param name="steps">The work that is done in the background.</param>
    /// <param name="store">The store.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="idGenerator">The id generator.</param>
    public OutboundPreviews(
        IEnumerable<IOutboundPreviewSource> sources,
        ResumableSteps steps,
        IStore store,
        IClock clock,
        IIdGenerator idGenerator)
    {
        _sources = sources;
        _steps = steps;
        _store = store;
        _clock = clock;
        _idGenerator = idGenerator;
    }

    /// <summary>
    /// Finds a campaign that can be checked.
    /// </summary>
    /// <param name="user">The user who asks.</param>
    /// <param name="sourceKey">The kind of campaign.</param>
    /// <param name="subjectId">The id of the campaign.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The campaign, or nothing when it doesn't exist or the user may not see it.</returns>
    public async Task<OutboundPreviewSubject> FindSubjectAsync(ClaimsPrincipal user, string sourceKey, string subjectId, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(subjectId) || GetSource(sourceKey) is not { } source
            ? null
            : await source.FindAsync(user, subjectId, cancellationToken);

    /// <summary>
    /// Finds the check of a campaign.
    /// </summary>
    /// <param name="sourceKey">The kind of campaign.</param>
    /// <param name="subjectId">The id of the campaign.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    public async Task<OutboundPreview> FindAsync(string sourceKey, string subjectId, CancellationToken cancellationToken = default)
    {
        await using var session = _store.CreateSession();

        return await FindAsync(session, sourceKey, subjectId, cancellationToken);
    }

    /// <summary>
    /// Asks for a check of a campaign. It replaces the one before; one that still runs goes on.
    /// </summary>
    /// <param name="sourceKey">The kind of campaign.</param>
    /// <param name="subjectId">The id of the campaign.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    public async Task<OutboundPreview> StartAsync(string sourceKey, string subjectId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(sourceKey);
        ArgumentException.ThrowIfNullOrEmpty(subjectId);

        await using var session = _store.CreateSession();

        var preview = await FindAsync(session, sourceKey, subjectId, cancellationToken);

        if (preview?.State != OutboundPreviewState.Running)
        {
            if (preview is not null)
            {
                // The old one goes first: a campaign has one, and the database keeps it that way.
                session.Delete(preview, OutboundRulesConstants.CollectionName);
                await session.FlushAsync(cancellationToken);
            }

            preview = new OutboundPreview
            {
                ItemId = _idGenerator.GenerateUniqueId(),
                SourceKey = sourceKey,
                SubjectId = subjectId,
                CreatedUtc = _clock.UtcNow,
            };

            await session.SaveAsync(preview, collection: OutboundRulesConstants.CollectionName, cancellationToken: cancellationToken);
            await session.SaveChangesAsync(cancellationToken);
        }

        await _steps.RequestAsync(OutboundPreviewStep.StepName, new Dictionary<string, string>(StringComparer.Ordinal) { [preview.ItemId] = string.Empty });

        return preview;
    }

    /// <summary>
    /// Changes a check that is under way.
    /// </summary>
    /// <param name="itemId">The id of the check.</param>
    /// <param name="changeAsync">Changes it.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The check, or nothing when it is gone or has ended.</returns>
    public async Task<OutboundPreview> ContinueAsync(string itemId, Func<OutboundPreview, Task> changeAsync, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(changeAsync);

        await using var session = _store.CreateSession();

        var preview = await session
            .Query<OutboundPreview, OutboundPreviewIndex>(index => index.ItemId == itemId, collection: OutboundRulesConstants.CollectionName)
            .FirstOrDefaultAsync(cancellationToken);

        if (preview?.State != OutboundPreviewState.Running)
        {
            return null;
        }

        await changeAsync(preview);

        if (preview.State != OutboundPreviewState.Running)
        {
            preview.EndedUtc = _clock.UtcNow;
            preview.Cursor = null;
        }

        await session.SaveAsync(preview, collection: OutboundRulesConstants.CollectionName, cancellationToken: cancellationToken);
        await session.SaveChangesAsync(cancellationToken);

        return preview;
    }

    /// <summary>
    /// Takes the contacts with one of some numbers out of every check. The counts stay.
    /// </summary>
    /// <param name="numbers">The numbers.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many contacts were taken out.</returns>
    public async Task<int> EraseAsync(IReadOnlyCollection<PhoneNumber> numbers, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(numbers);

        var erased = 0;

        if (numbers.Count == 0)
        {
            return erased;
        }

        await using var session = _store.CreateSession();

        for (var skip = 0; ; skip += EraseBatchSize)
        {
            OutboundPreview[] previews = [.. await session
                .Query<OutboundPreview, OutboundPreviewIndex>(collection: OutboundRulesConstants.CollectionName)
                .OrderBy(index => index.Id)
                .Skip(skip)
                .Take(EraseBatchSize)
                .ListAsync(cancellationToken)];

            foreach (var preview in previews)
            {
                var removed = preview.Findings.RemoveAll(finding => numbers.Contains(finding.Request.Destination));

                if (removed > 0)
                {
                    erased += removed;
                    await session.SaveAsync(preview, collection: OutboundRulesConstants.CollectionName, cancellationToken: cancellationToken);
                }
            }

            if (previews.Length < EraseBatchSize)
            {
                break;
            }
        }

        await session.SaveChangesAsync(cancellationToken);

        return erased;
    }

    /// <summary>
    /// Returns the kind of campaign with a key, or nothing.
    /// </summary>
    /// <param name="sourceKey">The key.</param>
    public IOutboundPreviewSource GetSource(string sourceKey)
        => _sources.FirstOrDefault(source => string.Equals(source.Key, sourceKey, StringComparison.Ordinal));

    private static Task<OutboundPreview> FindAsync(ISession session, string sourceKey, string subjectId, CancellationToken cancellationToken)
    {
        var key = OutboundPreviewIndex.GetSubjectKey(sourceKey, subjectId);

        return session
            .Query<OutboundPreview, OutboundPreviewIndex>(index => index.SubjectKey == key, collection: OutboundRulesConstants.CollectionName)
            .FirstOrDefaultAsync(cancellationToken);
    }
}
