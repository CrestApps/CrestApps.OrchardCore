namespace CrestApps.OrchardCore.Omnichannel.Core.Models;

/// <summary>
/// How sure the owner of an opportunity is that it closes in its period, for the sales forecast.
/// </summary>
public enum OpportunityForecastCategory
{
    /// <summary>
    /// In the pipeline: possible, not yet likely.
    /// </summary>
    Pipeline = 0,

    /// <summary>
    /// Could close in the period if things go well.
    /// </summary>
    BestCase = 1,

    /// <summary>
    /// Expected to close in the period.
    /// </summary>
    Commit = 2,

    /// <summary>
    /// Won or lost.
    /// </summary>
    Closed = 3,
}
