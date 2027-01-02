using System.Globalization;
using System.Reflection;
using CrestApps.Core;
using CrestApps.OrchardCore.Numbering;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Core.Indexes;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.Options;
using OrchardCore;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Surveys.Core.Runtime;

/// <summary>
/// Writes past responses straight to the store.
/// </summary>
public sealed class SurveyResponseImporter : ISurveyResponseImporter
{
    private static readonly PropertyInfo[] _properties =
    [
        .. typeof(SurveyResponse).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.CanRead && property.CanWrite && property.GetIndexParameters().Length == 0),
    ];

    private readonly SurveyResponseStore _responses;
    private readonly SurveyCollectorStore _collectors;
    private readonly SurveyInvitationStore _invitations;
    private readonly SurveyParticipationService _participation;
    private readonly SurveyAnonymitySecrets _secrets;
    private readonly SurveyContextKindOptions _contextKinds;
    private readonly INumberSequence _numbers;
    private readonly ISession _session;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyResponseImporter"/> class.
    /// </summary>
    /// <param name="responses">The response store.</param>
    /// <param name="collectors">The collector store.</param>
    /// <param name="invitations">The invitation store.</param>
    /// <param name="participation">Counts responses toward the limits of a respondent.</param>
    /// <param name="secrets">Gives the key a respondent is counted under.</param>
    /// <param name="contextKinds">The registered context kinds.</param>
    /// <param name="numbers">The sequence of the response numbers.</param>
    /// <param name="session">The session, to find the numbers the site's responses already use.</param>
    /// <param name="clock">The clock.</param>
    public SurveyResponseImporter(
        SurveyResponseStore responses,
        SurveyCollectorStore collectors,
        SurveyInvitationStore invitations,
        SurveyParticipationService participation,
        SurveyAnonymitySecrets secrets,
        IOptions<SurveyContextKindOptions> contextKinds,
        INumberSequence numbers,
        ISession session,
        IClock clock)
    {
        _responses = responses;
        _collectors = collectors;
        _invitations = invitations;
        _participation = participation;
        _secrets = secrets;
        _contextKinds = contextKinds.Value;
        _numbers = numbers;
        _session = session;
        _clock = clock;
    }

    /// <inheritdoc/>
    public async Task<SurveyResponseImportResult> ImportAsync(SurveyResponseImport import, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(import);

        var survey = import.Survey ?? throw new ArgumentException("The import has no survey.", nameof(import));
        var response = import.Response ?? throw new ArgumentException("The import has no response.", nameof(import));
        var existing = string.IsNullOrEmpty(response.ItemId) ? null : await _responses.FindByIdAsync(response.ItemId, cancellationToken);
        var anonymous = SurveyAnonymity.IsAnonymous(survey);

        response.SurveyId = survey.ItemId;
        response.CollectorId = await ResolveCollectorAsync(survey, response.CollectorId, import.CollectorName);

        if (!string.IsNullOrEmpty(response.InvitationId)
            && (await _invitations.FindByIdAsync(response.InvitationId, cancellationToken) is not { } invitation || invitation.SurveyId != survey.ItemId))
        {
            response.InvitationId = null;
            response.InvitationSeal = null;
        }

        if (!string.IsNullOrEmpty(response.ImportedFrom))
        {
            PrepareImported(survey, response, existing, anonymous);
        }

        if (anonymous)
        {
            // An anonymous response never carries who gave it, whatever the import says. It has no number either: the
            // site's sequence runs in the order responses start, so a number next to the numbers of identified responses
            // could name its respondent.
            response.UserId = null;
            response.Respondent = null;
            response.IpAddress = null;
            response.InvitationId = null;
            response.Number = null;
        }
        else if (existing is null)
        {
            response.Number = await GetNumberAsync(response.Number, cancellationToken);
        }
        else if (!string.IsNullOrEmpty(response.ImportedFrom))
        {
            response.Number = existing.Number;
        }

        if (existing is not null)
        {
            if (!ReferenceEquals(existing, response))
            {
                // The session tracks the instance it loaded; saving the given one would store a second document.
                Array.ForEach(_properties, property => property.SetValue(existing, property.GetValue(response)));
            }

            await _responses.UpdateAsync(existing, cancellationToken);

            return new SurveyResponseImportResult(existing, Created: false);
        }

        response.ItemId = !string.IsNullOrEmpty(response.ItemId) && UniqueId.IsValid(response.ItemId) ? response.ItemId : IdGenerator.GenerateId();
        response.ResumeTokenHash = null;
        await _responses.CreateAsync(response, cancellationToken);

        if (import.CountsTowardLimits && !anonymous && !response.IsTest)
        {
            await CountAsync(survey, response, cancellationToken);
        }

        return new SurveyResponseImportResult(response, Created: true);
    }

    private void PrepareImported(Survey survey, SurveyResponse response, SurveyResponse existing, bool anonymous)
    {
        var now = _clock.UtcNow;

        response.ImportedUtc = existing?.ImportedUtc ?? now;
        response.ModifiedUtc = now;
        response.DeadlineUtc = null;
        response.LastActivityUtc = response.LastActivityUtc == default ? response.CompletedUtc ?? response.StartedUtc : response.LastActivityUtc;

        if (response.Status == SurveyResponseStatus.InProgress)
        {
            // Nobody can go on with it here: the questions it drew and the time that was left stayed in the other system.
            response.Status = SurveyResponseStatus.Abandoned;
            response.CompletedUtc ??= response.LastActivityUtc;
        }

        if (!anonymous)
        {
            if (!string.IsNullOrEmpty(response.UserId))
            {
                response.Respondent ??= new PartyRef(PartyKinds.User, response.UserId);
            }

            return;
        }

        // The exact time of an answer could be looked up in the other system, which may know who was there.
        response.StartedUtc = DayOf(response.StartedUtc);
        response.LastActivityUtc = DayOf(response.LastActivityUtc);
        response.CompletedUtc = response.CompletedUtc is { } completed ? DayOf(completed) : null;
        response.StatementAcceptedUtc = null;
        response.Context = SurveyAnonymity.StoredContext(survey, response.Context, _contextKinds);

        foreach (var answer in response.Answers.Values)
        {
            answer.AnsweredUtc = DayOf(answer.AnsweredUtc);
        }
    }

    // Noon, so it is the same day in nearly every time zone.
    private static DateTime DayOf(DateTime utc)
        => utc == default ? utc : DateTime.SpecifyKind(utc.Date.AddHours(12), DateTimeKind.Utc);

    private async Task CountAsync(Survey survey, SurveyResponse response, CancellationToken cancellationToken)
    {
        var key = await _secrets.RespondentKeyAsync(survey, new SurveyRespondentIdentity { UserId = response.UserId }, invitation: null, cancellationToken);

        if (string.IsNullOrEmpty(key))
        {
            return;
        }

        await _participation.RecordStartedAsync(survey, key, response.Context, response.StartedUtc);

        if (response.Status == SurveyResponseStatus.Completed && response.CompletedUtc is { } completed)
        {
            await _participation.RecordCompletedAsync(survey, key, response.Context, completed);
        }
    }

    // The number of a new identified response. The given number is kept unless a response of this site already has it,
    // and the site's sequence moves past a kept number of its own series, so the next response started never repeats it.
    // A response with no number, or with one the site uses, gets the site's next number.
    private async Task<string> GetNumberAsync(string number, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(number)
            || await _session.QueryIndex<SurveyResponseIndex>(index => index.Number == number, collection: SurveysConstants.ResponsesCollectionName).CountAsync(cancellationToken) > 0)
        {
            return "R" + (await _numbers.NextAsync(SurveyResponseService.NumberSeries, cancellationToken: cancellationToken)).ToString("D7", CultureInfo.InvariantCulture);
        }

        if (number.Length > 1
            && number[0] == 'R'
            && long.TryParse(number.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            && value < long.MaxValue
            && value > (await _numbers.GetLastAsync(SurveyResponseService.NumberSeries, cancellationToken: cancellationToken) ?? 0))
        {
            await _numbers.SetNextAsync(SurveyResponseService.NumberSeries, value + 1, cancellationToken: cancellationToken);
        }

        return number;
    }

    // A response's collector on this site: the survey's collector of that name, then the one with that id, then the
    // survey's default collector. A response with no collector (a preview, or one from another system) keeps none.
    private async Task<string> ResolveCollectorAsync(Survey survey, string collectorId, string collectorName)
    {
        if (string.IsNullOrEmpty(collectorId) && string.IsNullOrEmpty(collectorName))
        {
            return null;
        }

        var collectors = await _collectors.ListBySurveyAsync(survey.ItemId);

        var match = (string.IsNullOrEmpty(collectorName) ? null : collectors.FirstOrDefault(collector => string.Equals(collector.Name, collectorName, StringComparison.OrdinalIgnoreCase)))
            ?? (string.IsNullOrEmpty(collectorId) ? null : collectors.FirstOrDefault(collector => collector.ItemId == collectorId))
            ?? await _collectors.FindDefaultAsync(survey.ItemId)
            ?? (collectors.Count > 0 ? collectors[0] : null);

        return match?.ItemId;
    }
}
