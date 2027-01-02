using CrestApps.Core;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// Asks the questions of a move and keeps their answers in YesSql.
/// </summary>
public sealed class MoodleMappingService : IMoodleMappingService
{
    private readonly IEnumerable<IMoodleMappingSection> _sections;
    private readonly ISession _session;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleMappingService"/> class.
    /// </summary>
    /// <param name="sections">What asks the questions.</param>
    /// <param name="session">The YesSql session.</param>
    /// <param name="clock">The clock.</param>
    public MoodleMappingService(
        IEnumerable<IMoodleMappingSection> sections,
        ISession session,
        IClock clock)
    {
        _sections = sections;
        _session = session;
        _clock = clock;
    }

    /// <inheritdoc/>
    public async Task<MoodleResolvedAnswers> ResolveAsync(IMoodleRecordSource source, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);

        var mapping = await GetLatestAsync(source.SiteKey, cancellationToken);
        var saved = mapping?.Answers ?? new MoodleAnswers();
        var sections = new List<MoodleQuestionSet>();
        var unanswered = new List<MoodleMappingQuestion>();
        var answers = new MoodleAnswers { Values = new Dictionary<string, string>(saved.Values, StringComparer.Ordinal) };

        foreach (var section in _sections.OrderBy(section => section.Order))
        {
            var questions = await section.GetQuestionsAsync(source, cancellationToken);

            if (questions.Count == 0)
            {
                continue;
            }

            sections.Add(new MoodleQuestionSet(section, questions));

            foreach (var question in questions)
            {
                // An answer that can't be chosen any more, such as a role that was deleted here, is no answer.
                if (question.FindOption(saved.Get(question.Key)) is not null)
                {
                    continue;
                }

                answers.Values.Remove(question.Key);

                if (string.IsNullOrEmpty(question.Suggestion))
                {
                    unanswered.Add(question);
                }
                else
                {
                    answers.Values[question.Key] = question.Suggestion;
                }
            }
        }

        return new MoodleResolvedAnswers
        {
            Version = mapping?.Version ?? 0,
            Sections = sections,
            Saved = saved,
            Answers = answers,
            Unanswered = unanswered,
        };
    }

    /// <inheritdoc/>
    public Task<MoodleMapping> GetLatestAsync(string siteKey, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(siteKey);

        return _session
            .Query<MoodleMapping, MoodleMappingIndex>(index => index.SiteKey == siteKey, collection: MoodleConstants.MoveCollectionName)
            .OrderByDescending(index => index.Version)
            .ThenByDescending(index => index.ItemId)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<MoodleMapping> SaveAsync(string siteKey, IReadOnlyDictionary<string, string> answers, string userId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(answers);

        var latest = await GetLatestAsync(siteKey, cancellationToken);
        var values = new Dictionary<string, string>(latest?.Answers.Values ?? new Dictionary<string, string>(), StringComparer.Ordinal);
        var changed = false;

        foreach (var (key, value) in answers)
        {
            var before = values.GetValueOrDefault(key);

            if (string.IsNullOrEmpty(value))
            {
                changed |= values.Remove(key);
            }
            else if (!string.Equals(before, value, StringComparison.Ordinal))
            {
                values[key] = value;
                changed = true;
            }
        }

        if (!changed && latest is not null)
        {
            return latest;
        }

        var mapping = new MoodleMapping
        {
            ItemId = UniqueId.GenerateId(),
            SiteKey = siteKey,
            Version = (latest?.Version ?? 0) + 1,
            Answers = new MoodleAnswers { Values = values },
            UserId = userId,
            CreatedUtc = _clock.UtcNow,
        };

        await _session.SaveAsync(mapping, collection: MoodleConstants.MoveCollectionName, cancellationToken: cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);

        return mapping;
    }
}
