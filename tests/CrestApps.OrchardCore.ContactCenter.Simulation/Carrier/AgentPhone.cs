namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// The soft phone of an agent, as the carrier reaches it.
/// </summary>
public sealed class AgentPhone
{
    /// <summary>
    /// Gets or sets a value indicating whether the phone is registered. One that isn't refuses every call.
    /// </summary>
    public bool IsOnline { get; set; }

    /// <summary>
    /// Gets or sets how long the phone takes to answer a leg it answers by itself.
    /// </summary>
    public TimeSpan AnswersAfter { get; set; } = TimeSpan.FromMilliseconds(700);
}
