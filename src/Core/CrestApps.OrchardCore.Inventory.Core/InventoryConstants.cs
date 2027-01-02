namespace CrestApps.OrchardCore.Inventory.Core;

public static partial class InventoryConstants
{
    /// <summary>
    /// The YesSql collection stock items, movements and their indexes live in.
    /// </summary>
    public const string CollectionName = "Inventory";

    /// <summary>
    /// The location every stock item belongs to until stores can have several.
    /// </summary>
    public const string DefaultLocationId = "default";

    /// <summary>
    /// The site settings group of the Inventory settings.
    /// </summary>
    public const string SettingsGroupId = "inventory";

    /// <summary>
    /// The name of the recipe and deployment step that sets stock counts.
    /// </summary>
    public const string StockRecipeStep = "Stock";

    /// <summary>
    /// The name of the recipe and deployment step that adds or updates the store's own stock locations.
    /// </summary>
    public const string StockLocationsRecipeStep = "StockLocations";

    public static class Features
    {
        public const string Inventory = "CrestApps.OrchardCore.Inventory";

        public const string StockAlerts = "CrestApps.OrchardCore.Inventory.StockAlerts";

        public const string PurchaseOrders = "CrestApps.OrchardCore.Inventory.PurchaseOrders";

        /// <summary>
        /// The inventory API under <c>api/commerce/v1</c>.
        /// </summary>
        public const string Api = "CrestApps.OrchardCore.Inventory.Api";

        /// <summary>
        /// Purchase requisitions: requests to buy stock for a demand (a quote, a ticket, a project), turned into
        /// purchase orders by supplier.
        /// </summary>
        public const string Requisitions = "CrestApps.OrchardCore.Inventory.Requisitions";

        /// <summary>
        /// Serial and lot tracking: serial numbers and lots recorded when stock is received and issued, and serialized
        /// units delivered to a customer made into assets.
        /// </summary>
        public const string Tracking = "CrestApps.OrchardCore.Inventory.Tracking";
    }

    /// <summary>
    /// The name of the recipe and deployment step of serial numbers and lots.
    /// </summary>
    public const string TrackedUnitsRecipeStep = "TrackedUnits";

    /// <summary>
    /// The name of the recipe and deployment step of stock held for a demand.
    /// </summary>
    public const string StockHoldsRecipeStep = "StockHolds";

    /// <summary>
    /// The source an asset made from a delivered serialized unit names in its external key, with the unit's id.
    /// </summary>
    public const string AssetKeySource = "Inventory";

    /// <summary>
    /// The approval type of a purchase order whose total needs approval before it is ordered.
    /// </summary>
    public const string PurchaseOrderApprovalType = "PurchaseOrder";

    /// <summary>
    /// The number series of purchase requisitions.
    /// </summary>
    public const string RequisitionNumberSeries = "Inventory.PurchaseRequisition";

    /// <summary>
    /// The name of the recipe and deployment step of purchase requisitions.
    /// </summary>
    public const string PurchaseRequisitionsRecipeStep = "PurchaseRequisitions";

    /// <summary>
    /// The name of the recipe and deployment step of supplier price lists.
    /// </summary>
    public const string SupplierPricesRecipeStep = "SupplierPrices";


    public static class Parts
    {
        public const string InventoryPart = "InventoryPart";
    }
}
