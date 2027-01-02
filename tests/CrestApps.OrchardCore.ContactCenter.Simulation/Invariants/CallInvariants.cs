namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// Everything that always holds.
/// </summary>
public static class CallInvariants
{
    /// <summary>
    /// Creates the checks for one run.
    /// </summary>
    /// <returns>The checks.</returns>
    public static IReadOnlyList<ICallInvariant> Create()
        =>
        [
            new EveryLegHasItsDecision(),
            new EveryCallIsLawful(),
            new NoAgentIsStuck(),
            new WrapUpEnds(),
            new OffersEnd(),
            new NobodyIsLeftAlone(),
            new CallsMatchTheCarrier(),
            new NobodyHasTwoCalls(),
            new CountsMatchTheCarrier(),
            new FewCallsAreAbandoned(),
            new NoRecordIsLost(),
            new NobodyIsCalledAfterAStop(),
            new NobodyIsLeftInSilence(),
            new NothingIsLeftOver(),
        ];
}
