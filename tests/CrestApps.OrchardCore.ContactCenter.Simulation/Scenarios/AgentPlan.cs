namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// How an agent works through a run.
/// </summary>
/// <param name="Number">Which agent: 1 and up.</param>
/// <param name="PhoneAnswersMs">How long the soft phone takes to answer a leg it answers by itself.</param>
/// <param name="ClicksAfterMs">How long the agent looks at an offer before taking it.</param>
/// <param name="WrapUpMs">How long the agent writes things up after a call. A negative one is forgotten.</param>
public sealed record AgentPlan(int Number, int PhoneAnswersMs, int ClicksAfterMs, int WrapUpMs);
