using System.Globalization;
using CrestApps.OrchardCore.Learning.Moodle.Core;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Attempts;
using CrestApps.OrchardCore.Surveys.Models;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Comparisons;

/// <summary>
/// Compares the replies to feedbacks and choices. Of the anonymous ones it compares how many there are and how often
/// each option was chosen, because nothing says which one is which.
/// </summary>
internal abstract class MoodleReplyChecker : MoodleRecordChecker
{
    private readonly MoodleResponses _responses;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleReplyChecker"/> class.
    /// </summary>
    /// <param name="responses">The responses.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="localClock">The clock of the site.</param>
    protected MoodleReplyChecker(
        MoodleResponses responses,
        IClock clock,
        ILocalClock localClock)
        : base(clock, localClock)
    {
        _responses = responses;
    }

    /// <inheritdoc />
    public override int Order => MoodleStageOrder.Attempts;

    /// <inheritdoc />
    public override IAsyncEnumerable<MoodleRecord> ReadAsync(MoodleCarryContext context, CancellationToken cancellationToken = default)
        => MoodleSurveyReplies.ReadAsync(context.Source, Kind, cancellationToken);

    /// <inheritdoc />
    protected override async Task CompareAsync(MoodleCarryContext context, IReadOnlyList<MoodleRecordCheck> checks, CancellationToken cancellationToken)
    {
        var contents = await MoodleActivityContents.GetAsync(context.Source);
        var responses = await _responses.GetAsync(checks.Where(check => !MoodleSurveyReplies.IsAnonymous(check.Record)).Select(check => check.Target.Id), cancellationToken);
        var anonymous = new Dictionary<string, IReadOnlyList<SurveyResponse>>(StringComparer.Ordinal);

        foreach (var check in checks)
        {
            var survey = MoodleReplyMapper.Read(await contents.OpenAsync(check.Plan.GroupId, check.Record.Get("coursemoduleid"), cancellationToken));

            if (survey is null)
            {
                check.Plan.Skip(MoodleReasons.NoQuestions);
            }
            else if (!MoodleSurveyReplies.IsAnonymous(check.Record))
            {
                Compare(check, survey, responses.GetValueOrDefault(check.Target.Id));
            }
            else
            {
                if (!anonymous.TryGetValue(check.Target.Id, out var all))
                {
                    anonymous[check.Target.Id] = all = await _responses.ListAnonymousAsync(check.Target.Id, cancellationToken);
                }

                CompareAnonymous(check, survey, all);
            }
        }
    }

    private static void Compare(MoodleRecordCheck check, MoodleSurvey survey, SurveyResponse response)
    {
        if (response is null)
        {
            check.Miss();

            return;
        }

        check.Comparison.Date(MoodleComparedFields.CompletedOn, check.Record.GetTimeUtc("timemodified"), response.CompletedUtc);
        check.Comparison.Text(MoodleComparedFields.Answers, Join(MoodleReplyMapper.Describe(check.Record, survey)), Join(MoodleReplyMapper.Describe(response, survey)));
        check.Settle();
    }

    private static void CompareAnonymous(MoodleRecordCheck check, MoodleSurvey survey, IReadOnlyList<SurveyResponse> responses)
    {
        check.Comparison.Text(MoodleComparedFields.Count, check.Record.Get(MoodleSurveyReplies.Count), responses.Count.ToString(CultureInfo.InvariantCulture));

        if (check.Record.Children.Count > 0)
        {
            check.Comparison.Text(
                MoodleComparedFields.Totals,
                Count(survey, [.. check.Record.Children.Select(reply => MoodleReplyMapper.Describe(reply, survey))]),
                Count(survey, [.. responses.Select(response => MoodleReplyMapper.Describe(response, survey))]));
        }

        check.Settle();
    }

    // What people wrote themselves is only counted: it can say who they are.
    private static string Count(MoodleSurvey survey, IReadOnlyList<IReadOnlyList<string>> replies)
        => string.Join("; ", survey.Questions.Index().Select(question =>
        {
            var answers = replies.Select(reply => reply.ElementAtOrDefault(question.Index)).Where(answer => !string.IsNullOrEmpty(answer)).ToList();

            return question.Item.Kind is MoodleSurveyQuestionKind.Text or MoodleSurveyQuestionKind.Number
                ? $"{question.Item.Text}: {answers.Count}"
                : $"{question.Item.Text}: {string.Join(", ", answers.GroupBy(answer => answer, StringComparer.Ordinal).OrderBy(group => group.Key, StringComparer.Ordinal).Select(group => $"{group.Key} {group.Count()}"))}";
        }));

    private static string Join(IReadOnlyList<string> answers)
        => string.Join(" / ", answers.Select(answer => answer ?? "-"));
}
