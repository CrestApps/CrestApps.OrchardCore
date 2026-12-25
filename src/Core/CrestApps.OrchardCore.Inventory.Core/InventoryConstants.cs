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

    public static class LinkKinds
    {
        /// <summary>
        /// An asset was bought through a purchase requisition.
        /// </summary>
        public const string ProcuredBy = "ProcuredBy";

        /// <summary>
        /// The inverse of <see cref="ProcuredBy"/>.
        /// </summary>
        public const string Procured = "Procured";

        /// <summary>
        /// An asset was delivered for a record other than a requisition, such as sold on an order or fitted on a work
        /// order.
        /// </summary>
        public const string DeliveredBy = "DeliveredBy";

        /// <summary>
        /// The inverse of <see cref="DeliveredBy"/>.
        /// </summary>
        public const string Delivered = "Delivered";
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

        /// <summary>
        /// A serial number or lot.
        /// </summary>
        public const string TrackedUnit = "TrackedUnit";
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
    /// The name of the recipe and deployment step of supplier price lists.
    /// </summary>
    public const string SupplierPricesRecipeStep = "SupplierPrices";


    /// <summary>
    /// The workflow events of procurement.
    /// </summary>
    public static class Events
    {
        public const string PurchaseRequisitionCreated = "PurchaseRequisitionCreated";

        public const string PurchaseRequisitionUpdated = "PurchaseRequisitionUpdated";

        public const string PurchaseRequisitionDeleted = "PurchaseRequisitionDeleted";

        public const string PurchaseRequisitionStatusChanged = "PurchaseRequisitionStatusChanged";

        public const string TrackedUnitReceived = "TrackedUnitReceived";

        public const string TrackedUnitUpdated = "TrackedUnitUpdated";

        public const string TrackedUnitIssued = "TrackedUnitIssued";

        public const string StockHeld = "StockHeld";

        public const string StockHoldReleased = "StockHoldReleased";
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

        /// <summary>
        /// One row per serial number or lot.
        /// </summary>
        public const string TrackedUnits = "TrackedUnits";
    }

    public static class Parts
    {
        public const string InventoryPart = "InventoryPart";
    }
}
