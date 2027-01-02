using System.Text.Json.Serialization;

namespace CrestApps.OrchardCore.Testing.Simulation;

/// <summary>
/// What goes wrong at a fault point.
/// </summary>
/// <param name="Kind">The kind, which the project that owns the boundary registers in <see cref="FaultKinds"/>.</param>
/// <param name="Arguments">What the kind needs to know, such as how long a delay is.</param>
[method: JsonConstructor]
public sealed record Fault(string Kind, IReadOnlyDictionary<string, string> Arguments)
{
    /// <summary>
    /// Initializes a new instance of the <see cref="Fault"/> class without arguments.
    /// </summary>
    /// <param name="kind">The kind.</param>
    public Fault(string kind)
        : this(kind, new Dictionary<string, string>(StringComparer.Ordinal))
    {
    }

    /// <inheritdoc/>
    public override string ToString()
        => Arguments.Count == 0 ? Kind : $"{Kind}({string.Join(", ", Arguments.OrderBy(item => item.Key, StringComparer.Ordinal).Select(item => $"{item.Key}={item.Value}"))})";
}
