namespace CrestApps.OrchardCore.Inventory.Core;

static partial class InventoryConstants
{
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
}
