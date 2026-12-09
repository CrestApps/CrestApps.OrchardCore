using CrestApps.OrchardCore.Surveys.Models;

namespace CrestApps.OrchardCore.Surveys.Core.Results;

/// <summary>
/// The answers to a survey's choice questions compared across the choices of a segment question
/// (<see cref="SurveyCrossTabulator"/>).
/// </summary>
public sealed class SurveyCrossTab
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyCrossTab"/> class.
    /// </summary>
    /// <param name="segmentQuestion">The segment question.</param>
    /// <param name="segments">The columns shown.</param>
    /// <param name="hiddenSegments">How many columns were left out because too few responses share them.</param>
    /// <param name="tables">One table per compared question.</param>
    public SurveyCrossTab(SurveyQuestion segmentQuestion, IReadOnlyList<SurveyCrossTabSegment> segments, int hiddenSegments, IReadOnlyList<SurveyCrossTabTable> tables)
    {
        SegmentQuestion = segmentQuestion;
        Segments = segments ?? [];
        HiddenSegments = hiddenSegments;
        Tables = tables ?? [];
    }

    /// <summary>
    /// Gets the segment question.
    /// </summary>
    public SurveyQuestion SegmentQuestion { get; }

    /// <summary>
    /// Gets the columns shown, one per choice of the segment question.
    /// </summary>
    public IReadOnlyList<SurveyCrossTabSegment> Segments { get; }

    /// <summary>
    /// Gets how many columns were left out because fewer responses than the minimum group size share them.
    /// </summary>
    public int HiddenSegments { get; }

    /// <summary>
    /// Gets one table per compared question.
    /// </summary>
    public IReadOnlyList<SurveyCrossTabTable> Tables { get; }
}
