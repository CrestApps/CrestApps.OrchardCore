using CrestApps.OrchardCore.Surveys.Controls;
using CrestApps.OrchardCore.Surveys.Core.Controls;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;

namespace CrestApps.OrchardCore.Surveys.Core.Results;

/// <summary>
/// Compares the answers to a survey's choice questions across the choices of one of them (a segment question), as the
/// Survey Results report does: one column per choice of the segment question, counting the completed responses that
/// chose it, and one table per other choice question without rows. A column fewer responses share than the minimum
/// group size of an anonymous survey is left out and counted, so no one can be recognized.
/// </summary>
public sealed class SurveyCrossTabulator
{
    /// <summary>
    /// The most choices of the segment question compared.
    /// </summary>
    public const int MaxSegments = 6;

    private readonly ISurveyAnswerAggregates _aggregates;
    private readonly ISurveyControlRegistry _registry;

    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyCrossTabulator"/> class.
    /// </summary>
    /// <param name="aggregates">The answer aggregates.</param>
    /// <param name="registry">The question type registry.</param>
    public SurveyCrossTabulator(ISurveyAnswerAggregates aggregates, ISurveyControlRegistry registry)
    {
        _aggregates = aggregates;
        _registry = registry;
    }

    /// <summary>
    /// Gets whether answers can be compared across the choices of a question: it offers choices and has no rows.
    /// </summary>
    /// <param name="question">The question.</param>
    /// <returns><see langword="true"/> when they can.</returns>
    public bool CanSegmentBy(SurveyQuestion question)
        => question is not null
            && _registry.GetControl(question.ControlType)?.Has(SurveyControlCapabilities.UsesChoices) == true
            && (question.Rows?.Count ?? 0) == 0;

    /// <summary>
    /// Compares the answers of the selected completed responses across the choices of a segment question.
    /// </summary>
    /// <param name="definition">The definition whose questions are compared.</param>
    /// <param name="filter">The filter of the answer aggregates.</param>
    /// <param name="segmentQuestion">The segment question.</param>
    /// <param name="minimumGroupSize">The fewest responses a column may count, or 0 for an identified survey.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The comparison; without columns when every column is too small.</returns>
    public async Task<SurveyCrossTab> TabulateAsync(SurveyDefinition definition, SurveyAnswerFilter filter, SurveyQuestion segmentQuestion, int minimumGroupSize, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(segmentQuestion);

        var segments = new List<(SurveyCrossTabSegment Segment, IReadOnlyCollection<string> ResponseIds)>();
        var hidden = 0;

        // Carried-forward choices are those of the question they come from.
        foreach (var choice in SurveyChoiceSource.GetChoices(segmentQuestion, definition).Where(choice => choice is not null && !choice.Retired).Take(MaxSegments))
        {
            var ids = await _aggregates.ResponsesWithChoiceAsync(filter, segmentQuestion.Id, choice.Id, cancellationToken) ?? [];

            if (minimumGroupSize > 0 && ids.Count < minimumGroupSize)
            {
                hidden++;

                continue;
            }

            segments.Add((new SurveyCrossTabSegment(choice.Id, choice.Text ?? choice.Value, ids.Count), ids));
        }

        var tables = new List<SurveyCrossTabTable>();

        if (segments.Count > 0)
        {
            foreach (var (_, question) in SurveyDefinitionQuestions.All(definition))
            {
                if (question.Id == segmentQuestion.Id || !CanSegmentBy(question))
                {
                    continue;
                }

                var counts = new List<IReadOnlyDictionary<string, long>>();

                foreach (var (_, ids) in segments)
                {
                    var choices = await _aggregates.CountChoicesAsync(Narrow(filter, ids), question.Id, cancellationToken);

                    counts.Add(choices?.GetValueOrDefault(string.Empty) ?? new Dictionary<string, long>());
                }

                var rows = SurveyChoiceSource.GetChoices(question, definition)
                    .Where(choice => choice is not null && !choice.Retired)
                    .Select(choice => new SurveyCrossTabRow(choice.Id, choice.Text ?? choice.Value, counts.Select(count => count.GetValueOrDefault(choice.Id ?? string.Empty)).ToList()))
                    .ToList();

                tables.Add(new SurveyCrossTabTable(question, rows));
            }
        }

        return new SurveyCrossTab(segmentQuestion, segments.Select(segment => segment.Segment).ToList(), hidden, tables);
    }

    private static SurveyAnswerFilter Narrow(SurveyAnswerFilter filter, IReadOnlyCollection<string> responseIds)
        => new()
        {
            SurveyId = filter.SurveyId,
            VersionNumbers = filter.VersionNumbers,
            CompletedFromUtc = filter.CompletedFromUtc,
            CompletedToUtc = filter.CompletedToUtc,
            CollectorId = filter.CollectorId,
            ContextKind = filter.ContextKind,
            ContextRef = filter.ContextRef,
            ResponseIds = responseIds,
        };
}
