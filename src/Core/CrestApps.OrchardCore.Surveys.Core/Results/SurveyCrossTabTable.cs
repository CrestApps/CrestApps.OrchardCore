using CrestApps.OrchardCore.Surveys.Models;

namespace CrestApps.OrchardCore.Surveys.Core.Results;

/// <summary>
/// One compared question of a <see cref="SurveyCrossTab"/>: a row per choice, a count per column.
/// </summary>
public sealed class SurveyCrossTabTable
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyCrossTabTable"/> class.
    /// </summary>
    /// <param name="question">The question.</param>
    /// <param name="rows">A row per choice.</param>
    public SurveyCrossTabTable(SurveyQuestion question, IReadOnlyList<SurveyCrossTabRow> rows)
    {
        Question = question;
        Rows = rows ?? [];
    }

    /// <summary>
    /// Gets the question.
    /// </summary>
    public SurveyQuestion Question { get; }

    /// <summary>
    /// Gets a row per choice of the question.
    /// </summary>
    public IReadOnlyList<SurveyCrossTabRow> Rows { get; }
}
