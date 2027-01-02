namespace CrestApps.OrchardCore.ResourcePlanning;

/// <summary>
/// The constants of Resource Planning.
/// </summary>
public static partial class ResourcePlanningConstants
{
    /// <summary>
    /// The YesSql collection allocations and capacity profiles are kept in.
    /// </summary>
    public const string CollectionName = "ResourcePlanning";

    /// <summary>
    /// The most work items one source returns for one query, so a board over many people stays bounded.
    /// </summary>
    public const int MaxWorkItems = 5000;

    /// <summary>
    /// The group of the site settings of Resource Planning.
    /// </summary>
    public const string SettingsGroupId = "resource-planning";

    /// <summary>
    /// The start of the name of the lock of a person's or a work role's allocations.
    /// </summary>
    public const string LockPrefix = "ResourcePlanning.";

    /// <summary>
    /// The most days a capacity request covers.
    /// </summary>
    public const int MaxDays = 400;

    /// <summary>
    /// The local time a contract day starts at, when a timed absence is set against it.
    /// </summary>
    public static readonly TimeOnly ContractDayStart = new(9, 0);
}
