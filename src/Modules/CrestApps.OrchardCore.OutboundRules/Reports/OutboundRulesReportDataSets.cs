namespace CrestApps.OrchardCore.OutboundRules.Reports;

/// <summary>
/// The stable names of the outbound rules report data source, its data sets, and the fields other data sets join on.
/// Report designs store them, so they must never change.
/// </summary>
public static class OutboundRulesReportDataSets
{
    /// <summary>
    /// The technical name of the data source.
    /// </summary>
    public const string Source = "OutboundRules";

    /// <summary>
    /// The outbound decisions data set: one row per contact that was allowed or refused.
    /// </summary>
    public const string Decisions = "OutboundDecisions";

    /// <summary>
    /// The outbound overrides data set: one row each time a person set a refusal aside.
    /// </summary>
    public const string Overrides = "OutboundOverrides";

    /// <summary>
    /// The name of the field that identifies a decision.
    /// </summary>
    public const string DecisionIdField = "DecisionId";

    /// <summary>
    /// The name of the date field of a decision.
    /// </summary>
    public const string CreatedUtcField = "CreatedUtc";
}
