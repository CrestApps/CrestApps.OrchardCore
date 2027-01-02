namespace CrestApps.OrchardCore.Inventory.Core;

static partial class InventoryConstants
{
    /// <summary>
    /// The record link kinds of procurement.
    /// </summary>
    /// <summary>
    /// The names of Inventory's routes other modules link to.
    /// </summary>
    public static class RouteNames
    {
        /// <summary>
        /// The search behind serial number pickers, with the <c>stockItemId</c> and an optional <c>locationId</c>; it
        /// answers up to 50 <c>{ value, text }</c> serial numbers in stock whose number starts with the <c>query</c>.
        /// </summary>
        public const string SerialNumberSearch = "CrestApps.Inventory.SerialNumberSearch";
    }
}
