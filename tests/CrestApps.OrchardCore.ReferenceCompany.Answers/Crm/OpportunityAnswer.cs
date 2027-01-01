namespace CrestApps.OrchardCore.ReferenceCompany;

/// <summary>
/// How an opportunity stands.
/// </summary>
/// <param name="Key">The key of the opportunity.</param>
/// <param name="Stage">The name of its stage.</param>
/// <param name="IsOpen">Whether it is neither won nor lost.</param>
/// <param name="Amount">What it is worth.</param>
/// <param name="Probability">The chance that it is won, from 0 to 100.</param>
/// <param name="CloseDate">The day it is expected to be decided, or was.</param>
/// <param name="IsLate">Whether it is open although that day is over.</param>
/// <param name="HasNextStep">Whether something is still planned with its contact.</param>
public sealed record OpportunityAnswer(
    string Key,
    string Stage,
    bool IsOpen,
    decimal Amount,
    int Probability,
    DateOnly CloseDate,
    bool IsLate,
    bool HasNextStep)
{
    /// <summary>
    /// Gets what it is worth times the chance that it is won.
    /// </summary>
    public decimal Weighted => Amount * Probability / 100m;
}
