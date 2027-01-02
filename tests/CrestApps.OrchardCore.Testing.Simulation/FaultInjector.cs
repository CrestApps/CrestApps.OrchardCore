namespace CrestApps.OrchardCore.Testing.Simulation;

/// <summary>
/// Asked at each fault point of a run what goes wrong there. It either follows a plan, or draws faults by their rates and
/// writes down what it drew, so that a run found by chance can be stored and repeated as a plan.
/// </summary>
public sealed class FaultInjector
{
    private readonly Dictionary<(string Boundary, string Name), int> _hits = [];
    private readonly Dictionary<FaultPoint, Fault> _plan;
    private readonly IReadOnlyList<FaultRate> _rates;
    private readonly SimulationRandom _random;
    private readonly List<PlannedFault> _happened = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="FaultInjector"/> class that follows a plan.
    /// </summary>
    /// <param name="plan">The plan.</param>
    public FaultInjector(FaultPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);

        _plan = plan.Items.ToDictionary(item => item.Point, item => item.Fault);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="FaultInjector"/> class that draws faults.
    /// </summary>
    /// <param name="rates">How often what goes wrong. The first one that happens wins.</param>
    /// <param name="random">Where the faults are drawn from.</param>
    public FaultInjector(IReadOnlyList<FaultRate> rates, SimulationRandom random)
    {
        ArgumentNullException.ThrowIfNull(rates);
        ArgumentNullException.ThrowIfNull(random);

        _rates = rates;
        _random = random;
    }

    /// <summary>
    /// Gets the faults that happened, as a plan that makes them happen again.
    /// </summary>
    public FaultPlan Happened => new([.. _happened]);

    /// <summary>
    /// Gets or sets a value indicating whether nothing goes wrong for now, such as while a run winds down.
    /// </summary>
    public bool IsPaused { get; set; }

    /// <summary>
    /// Passes a fault point.
    /// </summary>
    /// <param name="boundary">The boundary.</param>
    /// <param name="name">What is done there.</param>
    /// <returns>What goes wrong, or <see langword="null"/>.</returns>
    public Fault Pass(string boundary, string name)
    {
        var hit = _hits[(boundary, name)] = _hits.GetValueOrDefault((boundary, name)) + 1;

        if (IsPaused)
        {
            return null;
        }

        var point = new FaultPoint(boundary, name, hit);
        var fault = _plan is null ? Draw(boundary, name) : _plan.GetValueOrDefault(point);

        if (fault is not null)
        {
            _happened.Add(new PlannedFault(point, fault));
        }

        return fault;
    }

    private Fault Draw(string boundary, string name)
    {
        // A stream for each place: what is done at one place doesn't change the faults of another.
        var random = _random.Stream($"{boundary}/{name}");

        foreach (var rate in _rates)
        {
            if (rate.Boundary == boundary && (rate.Name == "*" || rate.Name == name) && random.NextBool(rate.Probability))
            {
                return rate.Create(random);
            }
        }

        return null;
    }
}
