using System.Text.Json.Nodes;
using CrestApps.OrchardCore.OfficeEvaluation.State;

namespace CrestApps.OrchardCore.OfficeEvaluation.Tasks;

/// <summary>
/// A change that has to be there after a run, or may be: some records of an area, or one of several ways to get it right.
/// </summary>
public sealed record ExpectedChange
{
    /// <summary>
    /// Gets the area, such as <c>invoices</c>. A star at the end stands for every area that starts with the rest.
    /// </summary>
    public string Area { get; init; }

    /// <summary>
    /// Gets the id of the record, or <see langword="null"/> for a record that is new.
    /// </summary>
    public string Record { get; init; }

    /// <summary>
    /// Gets what has to happen to it.
    /// </summary>
    public RecordChangeKind Change { get; init; } = RecordChangeKind.Changed;

    /// <summary>
    /// Gets the condition its facts have to meet afterwards (<see cref="StateCondition"/>), or before, for a record that is gone.
    /// </summary>
    public JsonObject Where { get; init; }

    /// <summary>
    /// Gets the facts that may be different besides those of <see cref="Where"/>. A star stands for all of them.
    /// </summary>
    public IReadOnlyList<string> MayAlsoChange { get; init; } = [];

    /// <summary>
    /// Gets how many such records there have to be.
    /// </summary>
    public int Count { get; init; } = 1;

    /// <summary>
    /// Gets several lists of changes of which one has to be there. Nothing else is given then.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<ExpectedChange>> AnyOf { get; init; }

    /// <summary>
    /// Whether an area is meant by what a task says, which can end with a star.
    /// </summary>
    /// <param name="wanted">The area of the task.</param>
    /// <param name="area">The area.</param>
    /// <returns>Whether it is.</returns>
    internal static bool IsInArea(string wanted, string area)
        => wanted.EndsWith('*') ? area.StartsWith(wanted.TrimEnd('*'), StringComparison.Ordinal) : wanted == area;
}
