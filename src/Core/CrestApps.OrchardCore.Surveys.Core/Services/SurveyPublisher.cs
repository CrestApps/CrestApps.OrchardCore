using CrestApps.OrchardCore.Surveys.Controls;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using OrchardCore;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Surveys.Core.Services;

/// <summary>
/// Checks, compares and publishes survey drafts as immutable versions.
/// </summary>
public sealed class SurveyPublisher : ISurveyPublisher
{
    private readonly ISurveyManager _surveyManager;
    private readonly SurveyVersionStore _versionStore;
    private readonly SurveyCollectorStore _collectorStore;
    private readonly ISurveyVersionCache _versionCache;
    private readonly ISurveyDefinitionValidator _validator;
    private readonly ISurveyDefinitionDiffer _differ;
    private readonly SurveyBankDrawResolver _bankDrawResolver;
    private readonly IEnumerable<ISurveyObserver> _observers;
    private readonly ISurveyControlRegistry _registry;
    private readonly IClock _clock;
    private readonly global::YesSql.ISession _session;

    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyPublisher"/> class.
    /// </summary>
    /// <param name="surveyManager">The survey manager.</param>
    /// <param name="versionStore">The version store.</param>
    /// <param name="collectorStore">The collector store.</param>
    /// <param name="versionCache">The version cache.</param>
    /// <param name="validator">The definition validator.</param>
    /// <param name="differ">The definition differ.</param>
    /// <param name="bankDrawResolver">The bank draw resolver.</param>
    /// <param name="observers">The survey observers.</param>
    /// <param name="registry">The question type registry.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="session">The YesSql session the survey is saved in.</param>
    public SurveyPublisher(
        ISurveyManager surveyManager,
        SurveyVersionStore versionStore,
        SurveyCollectorStore collectorStore,
        ISurveyVersionCache versionCache,
        ISurveyDefinitionValidator validator,
        ISurveyDefinitionDiffer differ,
        SurveyBankDrawResolver bankDrawResolver,
        IEnumerable<ISurveyObserver> observers,
        ISurveyControlRegistry registry,
        IClock clock,
        global::YesSql.ISession session)
    {
        _surveyManager = surveyManager;
        _versionStore = versionStore;
        _collectorStore = collectorStore;
        _versionCache = versionCache;
        _validator = validator;
        _differ = differ;
        _bankDrawResolver = bankDrawResolver;
        _observers = observers;
        _registry = registry;
        _clock = clock;
        _session = session;
    }

    /// <inheritdoc />
    public async Task<SurveyPublishPreview> PreviewAsync(Survey survey, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(survey);

        var (resolved, messages) = await ResolveAndValidateAsync(survey, cancellationToken);
        var published = await _versionCache.GetPublishedAsync(survey, cancellationToken);

        return new SurveyPublishPreview
        {
            Messages = messages,
            Diff = _differ.Compare(published?.Definition, resolved),
        };
    }

    /// <inheritdoc />
    public async Task<SurveyPublishResult> PublishAsync(string surveyId, string notes, string actorId, CancellationToken cancellationToken = default)
    {
        var survey = await _surveyManager.FindByIdAsync(surveyId, cancellationToken);

        if (survey is null)
        {
            return new SurveyPublishResult { Error = SurveyErrorCode.NotFound };
        }

        if (survey.Status == SurveyStatus.Archived)
        {
            return new SurveyPublishResult { Error = SurveyErrorCode.InvalidState };
        }

        var (resolved, messages) = await ResolveAndValidateAsync(survey, cancellationToken);

        if (messages.Any(message => message.IsError))
        {
            return new SurveyPublishResult { Error = SurveyErrorCode.InvalidDefinition, Messages = messages };
        }

        // The numbers come from the version index: no earlier version is loaded to number the new one.
        var numbers = await _versionStore.ListNumbersAsync(survey.ItemId, cancellationToken);
        var number = Math.Max(survey.PublishedVersionNumber, numbers.Count == 0 ? 0 : numbers.Max()) + 1;
        var version = new SurveyVersion
        {
            ItemId = IdGenerator.GenerateId(),
            SurveyId = survey.ItemId,
            Number = number,
            Definition = resolved,
            PublishedUtc = _clock.UtcNow,
            PublishedBy = actorId,
            Notes = notes,
            ContentHash = SurveyContentHash.Compute(resolved),
        };

        await _versionStore.CreateAsync(version, cancellationToken);

        // The number is read before anything is written, so two publishes at once would both take it. Saving the survey
        // with a concurrency check makes the second commit fail (and roll back its version) instead. A lock with a save
        // here would not do: the upgrade steps publish in a loop, and a save mid-loop detaches documents read before it.
        await _session.SaveAsync(survey, checkConcurrency: true, collection: SurveysConstants.CollectionName, cancellationToken: cancellationToken);

        survey.PublishedVersionId = version.ItemId;
        survey.PublishedVersionNumber = number;
        survey.HasUnpublishedChanges = false;

        if (survey.Status == SurveyStatus.Draft)
        {
            survey.Status = SurveyStatus.Open;
        }

        await _surveyManager.UpdateAsync(survey, data: null, cancellationToken);

        // The concurrency check runs when the survey is written, so it is written now, before the observers run: a
        // publish that lost the race throws here (and its session rolls back) instead of at the end of the request, after
        // webhooks, workflows and the audit trail heard of a version that was never saved. A flush doesn't commit, so
        // nothing read earlier is detached.
        await _session.FlushAsync(cancellationToken);

        if (!survey.NoDefaultWebLink && await _collectorStore.FindDefaultAsync(survey.ItemId, cancellationToken) is null)
        {
            await _collectorStore.CreateAsync(new SurveyCollector
            {
                ItemId = IdGenerator.GenerateId(),
                SurveyId = survey.ItemId,
                Name = "Web link",
                Kind = SurveyCollectorKinds.WebLink,
                Token = SurveyNames.NewToken(),
                Status = CollectorStatus.Open,
                IsDefault = true,
                CreatedUtc = _clock.UtcNow,
                ModifiedUtc = _clock.UtcNow,
                OwnerId = actorId,
            }, cancellationToken);
        }

        foreach (var observer in _observers)
        {
            await observer.PublishedAsync(survey, version);
        }

        return new SurveyPublishResult { Version = version, Messages = messages };
    }

    /// <inheritdoc />
    public async Task<SurveyErrorCode> RestoreAsync(string surveyId, string versionId, DateTime? expectedDraftModifiedUtc = null, CancellationToken cancellationToken = default)
    {
        var survey = await _surveyManager.FindByIdAsync(surveyId, cancellationToken);

        if (survey is null)
        {
            return SurveyErrorCode.NotFound;
        }

        var version = await _versionCache.GetAsync(versionId, cancellationToken);

        if (version is null || version.SurveyId != survey.ItemId)
        {
            return SurveyErrorCode.NotFound;
        }

        var draft = SurveyDefinitionCloner.Clone(version.Definition);
        SurveyBankDrawResolver.RemoveResolved(draft);

        var result = await _surveyManager.SaveDraftAsync(survey, draft, expectedDraftModifiedUtc, cancellationToken);

        // The draft is the published version again (Discard, or restoring it on the versions page), so it has no
        // unpublished changes. Both writes are to the same survey in one uncommitted session, so they commit once.
        if (result == SurveyErrorCode.None && string.Equals(versionId, survey.PublishedVersionId, StringComparison.Ordinal))
        {
            survey.HasUnpublishedChanges = false;
            await _surveyManager.UpdateAsync(survey, null, cancellationToken);
        }

        return result;
    }

    private async Task<(SurveyDefinition Resolved, List<SurveyValidationMessage> Messages)> ResolveAndValidateAsync(Survey survey, CancellationToken cancellationToken)
    {
        var resolved = SurveyDefinitionCloner.Clone(survey.Draft) ?? new SurveyDefinition();
        var messages = new List<SurveyValidationMessage>();

        messages.AddRange(await _bankDrawResolver.ResolveAsync(resolved, cancellationToken));

        // A draft that came in another way than the survey manager (a recipe) may still name choices by their text.
        SurveyRuleChoices.UseIds(resolved, _registry);

        var context = await _validator.ValidateAsync(survey, resolved, cancellationToken);
        messages.AddRange(context.Messages);

        return (resolved, messages);
    }
}
