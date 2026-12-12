namespace CrestApps.OrchardCore.Inventory.Core;

public static class InventoryConstants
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
    }

    /// <summary>
    /// The record kinds of the procurement records, as record references name them. They are stored, so they never change.
    /// </summary>
    public static class RecordKinds
    {
        /// <summary>
        /// A purchase requisition.
        /// </summary>
        public const string PurchaseRequisition = "PurchaseRequisition";

        /// <summary>
        /// A purchase order.
        /// </summary>
        public const string PurchaseOrder = "PurchaseOrder";
    }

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
    /// The workflow events of procurement.
    /// </summary>
    public static class Events
    {
        public const string PurchaseRequisitionCreated = "PurchaseRequisitionCreated";

        public const string PurchaseRequisitionUpdated = "PurchaseRequisitionUpdated";

        public const string PurchaseRequisitionDeleted = "PurchaseRequisitionDeleted";

        public const string PurchaseRequisitionStatusChanged = "PurchaseRequisitionStatusChanged";
    }

    /// <summary>
    /// The technical names of the procurement data sets of the Inventory data source.
    /// </summary>
    public static class DataSets
    {
        /// <summary>
        /// One row per account that is a supplier.
        /// </summary>
        public const string Suppliers = "Suppliers";

        /// <summary>
        /// One row per purchase requisition, without its costs.
        /// </summary>
        public const string PurchaseRequisitions = "PurchaseRequisitions";

        /// <summary>
        /// One row per line of a purchase requisition, with its cost.
        /// </summary>
        public const string PurchaseRequisitionLines = "PurchaseRequisitionLines";
    }

    public static class Parts
    {
        public const string InventoryPart = "InventoryPart";
    }
}
