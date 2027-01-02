namespace CrestApps.OrchardCore.Inventory.Core;

static partial class InventoryConstants
{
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
}
