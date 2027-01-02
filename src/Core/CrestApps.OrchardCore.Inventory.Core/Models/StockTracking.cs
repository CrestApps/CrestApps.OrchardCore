namespace CrestApps.OrchardCore.Inventory.Core.Models;

/// <summary>
/// How the units of a product are told apart.
/// </summary>
public enum StockTracking
{
    /// <summary>
    /// Units are only counted.
    /// </summary>
    None = 0,

    /// <summary>
    /// Each unit has its own serial number, recorded when it is received and issued.
    /// </summary>
    Serial = 1,

    /// <summary>
    /// Units come in lots (batches) with a lot number, recorded when they are received and issued.
    /// </summary>
    Lot = 2,
}
