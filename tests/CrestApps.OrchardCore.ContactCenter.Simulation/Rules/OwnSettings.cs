using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.Testing.Simulation;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// What a company asks for itself on top of the laws.
/// </summary>
/// <param name="StopReachesEveryChannel">Whether a stop in one channel counts in the others.</param>
/// <param name="CallbackDays">How old a request to be called back may be.</param>
/// <param name="RegistryDays">How old a copy of a registry may be.</param>
/// <param name="AttemptsADay">How often one person may be tried in a day.</param>
internal sealed record OwnSettings(
    bool StopReachesEveryChannel = false,
    int? CallbackDays = null,
    int? RegistryDays = null,
    int? AttemptsADay = null)
{
    /// <summary>
    /// A company that asks for nothing.
    /// </summary>
    public static readonly OwnSettings None = new();

    /// <summary>
    /// Makes random settings. Most companies have none.
    /// </summary>
    /// <param name="random">What decides.</param>
    /// <returns>The settings.</returns>
    public static OwnSettings Create(SimulationRandom random)
        => random.NextBool(0.7)
            ? None
            : new OwnSettings(
                random.NextBool(0.5),
                random.NextBool(0.5) ? random.Next(1, 60) : null,
                random.NextBool(0.5) ? random.Next(1, 60) : null,
                random.NextBool(0.5) ? random.Next(1, 6) : null);

    /// <summary>
    /// Writes the settings to what the gate reads.
    /// </summary>
    /// <param name="site">What the gate reads.</param>
    public void Apply(SiteRulesFact site)
    {
        site.StopAppliesToEveryChannel = StopReachesEveryChannel;
        site.CallbackRequestDays = CallbackDays;
        site.RegistryCopyDays = RegistryDays;
        site.MaximumAttempts = AttemptsADay;
    }
}
