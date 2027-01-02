namespace CrestApps.OrchardCore.Testing.Simulation;

/// <summary>
/// The kinds of faults a simulation knows. A carrier that loses a hang-up is not a database that loses a commit, so each
/// project registers the kinds of its own boundaries. A plan with a kind nobody knows is refused instead of being ignored.
/// </summary>
public sealed class FaultKinds
{
    private readonly Dictionary<string, string> _kinds = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets the kinds with what each one does.
    /// </summary>
    public IReadOnlyDictionary<string, string> All => _kinds;

    /// <summary>
    /// Adds a kind.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <param name="description">What happens.</param>
    /// <returns>These kinds.</returns>
    public FaultKinds Add(string kind, string description)
    {
        ArgumentException.ThrowIfNullOrEmpty(kind);

        _kinds.Add(kind, description);

        return this;
    }

    /// <summary>
    /// Refuses a plan with a kind nobody registered.
    /// </summary>
    /// <param name="plan">The plan.</param>
    /// <exception cref="InvalidOperationException">Thrown when the plan has an unknown kind.</exception>
    public void Validate(FaultPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);

        var unknown = plan.Items.Select(item => item.Fault.Kind).Where(kind => !_kinds.ContainsKey(kind)).Distinct(StringComparer.Ordinal).ToArray();

        if (unknown.Length > 0)
        {
            throw new InvalidOperationException($"No fault of the kind {string.Join(", ", unknown)} is registered. Known are: {string.Join(", ", _kinds.Keys.Order(StringComparer.Ordinal))}.");
        }
    }
}
