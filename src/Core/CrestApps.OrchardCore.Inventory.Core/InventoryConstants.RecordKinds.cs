namespace CrestApps.OrchardCore.Inventory.Core;

static partial class InventoryConstants
{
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
}
