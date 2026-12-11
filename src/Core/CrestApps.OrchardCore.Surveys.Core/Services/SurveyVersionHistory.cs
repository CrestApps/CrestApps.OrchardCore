using System.Globalization;
using CrestApps.OrchardCore.Surveys.Core.Indexes;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;

namespace CrestApps.OrchardCore.Surveys.Core.Services;

/// <summary>
/// The work of a survey's Versions page: a page of its published versions read from the version index, a version found
/// by number or id, and restoring a version into the draft with its audit record. The page and the AI version tools
/// share it.
/// </summary>
public sealed class SurveyVersionHistory
{
    private readonly SurveyVersionStore _store;
    private readonly ISurveyVersionCache _cache;
    private readonly ISurveyPublisher _publisher;
    private readonly ISurveyAuditTrail _auditTrail;

    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyVersionHistory"/> class.
    /// </summary>
    /// <param name="store">The version store.</param>
    /// <param name="cache">The version cache.</param>
    /// <param name="publisher">The publisher, which restores a version.</param>
    /// <param name="auditTrail">The audit trail.</param>
    public SurveyVersionHistory(SurveyVersionStore store, ISurveyVersionCache cache, ISurveyPublisher publisher, ISurveyAuditTrail auditTrail)
    {
        _store = store;
        _cache = cache;
        _publisher = publisher;
        _auditTrail = auditTrail;
    }

    /// <summary>
    /// Reads a page of a survey's versions, newest first, and how many it has. The versions hold the number, date,
    /// publisher and notes the index holds, without their definition, so none is loaded; a row indexed before those
    /// columns existed is read from its version until the reindex step reaches it.
    /// </summary>
    /// <param name="surveyId">The survey.</param>
    /// <param name="skip">How many to skip.</param>
    /// <param name="take">How many to read.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The count and the versions.</returns>
    public async Task<(int Count, IReadOnlyList<SurveyVersion> Versions)> PageAsync(string surveyId, int skip, int take, CancellationToken cancellationToken = default)
    {
        var (count, rows) = await _store.PageRowsAsync(surveyId, skip, take, cancellationToken);
        var versions = new List<SurveyVersion>();

        foreach (var row in rows)
        {
            versions.Add(row.PublishedBy is null
                ? await _cache.GetAsync(row.ItemId, cancellationToken) ?? SummaryOf(row)
                : SummaryOf(row));
        }

        return (count, versions);
    }

    /// <summary>
    /// Finds a version of a survey by its number or its id.
    /// </summary>
    /// <param name="surveyId">The survey.</param>
    /// <param name="reference">The version's number or id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The version, or <see langword="null"/> when the survey has no such version.</returns>
    public async Task<SurveyVersion> FindAsync(string surveyId, string reference, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(surveyId) || string.IsNullOrWhiteSpace(reference))
        {
            return null;
        }

        var value = reference.Trim();

        if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number)
            && await _store.FindByNumberAsync(surveyId, number, cancellationToken) is { } numbered)
        {
            return numbered;
        }

        var version = await _cache.GetAsync(value, cancellationToken);

        return version is not null && string.Equals(version.SurveyId, surveyId, StringComparison.Ordinal) ? version : null;
    }

    /// <summary>
    /// Copies a version's definition into a survey's draft and records it in the audit trail. The caller checked that the
    /// person may edit and publish the survey.
    /// </summary>
    /// <param name="survey">The survey.</param>
    /// <param name="versionId">The version.</param>
    /// <param name="expectedDraftModifiedUtc">When the draft the person saw last changed; a draft changed since is not
    /// replaced (<see cref="SurveyErrorCode.Busy"/>).</param>
    /// <param name="actorId">The id of the person who restores it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The error, or <see cref="SurveyErrorCode.None"/>.</returns>
    public async Task<SurveyErrorCode> RestoreAsync(Survey survey, string versionId, DateTime? expectedDraftModifiedUtc, string actorId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(survey);

        var result = await _publisher.RestoreAsync(survey.ItemId, versionId, expectedDraftModifiedUtc, cancellationToken);

        if (result == SurveyErrorCode.None)
        {
            var version = await _cache.GetAsync(versionId, cancellationToken);

            await _auditTrail.RecordAsync(SurveyAuditEvents.SurveyRestored, new SurveyAuditEntry
            {
                ActorId = actorId,
                SurveyId = survey.ItemId,
                SurveyName = survey.Name,
                VersionNumber = version?.Number,
            }, cancellationToken);
        }

        return result;
    }

    /// <summary>
    /// Gets the fields of a version the list shows, from its index row; the definition is left out.
    /// </summary>
    /// <param name="row">The index row.</param>
    /// <returns>The version's summary.</returns>
    public static SurveyVersion SummaryOf(SurveyVersionIndex row)
    {
        ArgumentNullException.ThrowIfNull(row);

        return new()
        {
            ItemId = row.ItemId,
            SurveyId = row.SurveyId,
            Number = row.Number,
            PublishedUtc = row.PublishedUtc,
            PublishedBy = string.IsNullOrEmpty(row.PublishedBy) ? null : row.PublishedBy,
            Notes = row.Notes,
        };
    }
}
