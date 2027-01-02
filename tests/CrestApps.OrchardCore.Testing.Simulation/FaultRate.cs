namespace CrestApps.OrchardCore.Testing.Simulation;

/// <summary>
/// How often a fault happens at a place.
/// </summary>
/// <param name="Boundary">The boundary.</param>
/// <param name="Name">What is done there, or <c>*</c> for everything at the boundary.</param>
/// <param name="Probability">How likely it is each time, from 0 to 1.</param>
/// <param name="Create">Draws the fault.</param>
public sealed record FaultRate(string Boundary, string Name, double Probability, Func<SimulationRandom, Fault> Create)
{
    /// <summary>
    /// Initializes a new instance of the <see cref="FaultRate"/> class for a fault without arguments.
    /// </summary>
    /// <param name="boundary">The boundary.</param>
    /// <param name="name">What is done there, or <c>*</c>.</param>
    /// <param name="probability">How likely it is each time.</param>
    /// <param name="kind">The kind of the fault.</param>
    public FaultRate(string boundary, string name, double probability, string kind)
        : this(boundary, name, probability, _ => new Fault(kind))
    {
    }
}
