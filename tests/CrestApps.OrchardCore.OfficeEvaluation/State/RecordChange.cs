using System.Text.Json.Nodes;

namespace CrestApps.OrchardCore.OfficeEvaluation.State;

/// <summary>
/// A record that is not what it was before a run.
/// </summary>
/// <param name="Area">The area of the state, such as <c>invoices</c>.</param>
/// <param name="Id">The record's id in the area.</param>
/// <param name="Kind">What happened to it.</param>
/// <param name="Before">Its facts before, or <see langword="null"/> when it is new.</param>
/// <param name="After">Its facts after, or <see langword="null"/> when it is gone.</param>
public sealed record RecordChange(string Area, string Id, RecordChangeKind Kind, JsonObject Before, JsonObject After)
{
    /// <summary>
    /// Gets the names of the facts that are different. All of them for a record that is new or gone, and for a stored document
    /// only those that its area doesn't show.
    /// </summary>
    public IReadOnlyList<string> Fields { get; init; } =
    [
        .. (Before ?? []).Select(property => property.Key)
            .Union((After ?? []).Select(property => property.Key), StringComparer.Ordinal)
            .Where(name => !JsonNode.DeepEquals(Before?[name], After?[name]))
            .Order(StringComparer.Ordinal),
    ];

    /// <inheritdoc/>
    public override string ToString()
        => Kind switch
        {
            RecordChangeKind.Added => $"new {Area} '{Id}' {After.ToJsonString()}",
            RecordChangeKind.Removed => $"removed {Area} '{Id}'",
            _ => $"{Area} '{Id}': {string.Join(", ", Fields.Select(name => $"{name} from {Describe(Before[name])} to {Describe(After[name])}"))}",
        };

    private static string Describe(JsonNode value)
        => value?.ToJsonString() ?? "nothing";
}
