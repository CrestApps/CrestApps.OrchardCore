namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// Something that always holds in a run. One instance watches one run, so it can remember since when something is wrong.
/// </summary>
public interface ICallInvariant
{
    /// <summary>
    /// Gets the id, such as <c>I3</c>.
    /// </summary>
    string Id { get; }

    /// <summary>
    /// Looks at a moment of the run.
    /// </summary>
    /// <param name="view">The moment.</param>
    /// <returns>What doesn't hold, in words that name who and what.</returns>
    IEnumerable<string> Check(WorldView view);
}
