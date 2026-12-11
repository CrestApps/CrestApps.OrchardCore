namespace CrestApps.OrchardCore.AI;

/// <summary>
/// The content parts that the generic content tool (<c>createOrUpdateContentItem</c>) must not change, by technical part
/// name. A module adds a part here when its editor applies rules that a raw JSON update would skip (permissions,
/// checks or side effects), and names the tools that change the part the way its editor does. The content tool then
/// refuses a change to that part and points to those tools; the item's other parts stay editable.
/// Register a part with <see cref="AIContentPartGuardServiceCollectionExtensions.AddAIContentPartGuard"/>.
/// </summary>
public sealed class AIContentPartGuardOptions
{
    private readonly Dictionary<string, AIContentPartGuard> _parts = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets the guarded parts, by technical part name (such as <c>CoursePart</c>). A name is matched without regard to case.
    /// </summary>
    public IReadOnlyDictionary<string, AIContentPartGuard> Parts
        => _parts;

    /// <summary>
    /// Guards a part. When two modules guard the same part, the tool names of both are kept, and so are both reasons.
    /// </summary>
    /// <param name="partName">The technical name of the part, such as <c>CoursePart</c>.</param>
    /// <param name="reason">Why the content tool must not change the part, in plain words, such as "the course
    /// editor checks who may change the course's staff".</param>
    /// <param name="toolNames">The tools that change the part instead, such as <c>saveCourseSettings</c>.</param>
    /// <returns>The options.</returns>
    public AIContentPartGuardOptions Guard(string partName, string reason, params string[] toolNames)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(partName);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);

        var names = (toolNames ?? [])
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name.Trim());

        if (_parts.TryGetValue(partName, out var existing))
        {
            var reasons = existing.Reason.Contains(reason.Trim(), StringComparison.OrdinalIgnoreCase)
                ? existing.Reason
                : $"{existing.Reason}; {reason.Trim()}";

            _parts[partName] = new AIContentPartGuard(
                existing.PartName,
                reasons,
                [.. existing.ToolNames.Concat(names).Distinct(StringComparer.OrdinalIgnoreCase)]);

            return this;
        }

        _parts[partName] = new AIContentPartGuard(
            partName.Trim(),
            reason.Trim(),
            [.. names.Distinct(StringComparer.OrdinalIgnoreCase)]);

        return this;
    }
}

/// <summary>
/// A content part the generic content tool must not change, why, and the tools that change it instead.
/// </summary>
/// <param name="PartName">The technical name of the part, such as <c>CoursePart</c>.</param>
/// <param name="Reason">Why the content tool must not change the part, in plain words.</param>
/// <param name="ToolNames">The tools that change the part instead.</param>
public sealed record AIContentPartGuard(string PartName, string Reason, IReadOnlyList<string> ToolNames);
