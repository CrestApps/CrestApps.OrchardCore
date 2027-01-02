namespace CrestApps.OrchardCore.OutboundRules.Facts;

/// <summary>
/// What a database of reassigned numbers says.
/// </summary>
public enum ReassignedNumberAnswer
{
    /// <summary>
    /// The number still belongs to the person who agreed.
    /// </summary>
    No,

    /// <summary>
    /// The number was given up after the person agreed.
    /// </summary>
    Yes,

    /// <summary>
    /// The database has nothing about the number.
    /// </summary>
    NoData,
}
