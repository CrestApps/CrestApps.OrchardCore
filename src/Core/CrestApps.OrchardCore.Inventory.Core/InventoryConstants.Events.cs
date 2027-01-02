namespace CrestApps.OrchardCore.Inventory.Core;

static partial class InventoryConstants
{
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
}
