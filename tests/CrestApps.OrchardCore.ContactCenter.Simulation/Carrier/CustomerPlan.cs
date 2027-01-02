namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// What a person does on one call.
/// </summary>
/// <param name="Answer">What happens when the person is called.</param>
/// <param name="RingMs">How long it rings before that.</param>
/// <param name="TalkMs">How long the person stays once connected, when the agent doesn't end it earlier.</param>
/// <param name="PatienceMs">How long the person waits for somebody to come on the line.</param>
public sealed record CustomerPlan(CustomerAnswer Answer, int RingMs, int TalkMs, int PatienceMs);
