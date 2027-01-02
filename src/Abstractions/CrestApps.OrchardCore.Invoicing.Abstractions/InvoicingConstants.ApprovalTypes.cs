namespace CrestApps.OrchardCore.Invoicing;

static partial class InvoicingConstants
{
    /// <summary>
    /// The approval types Invoicing registers with Approvals.
    /// </summary>
    public static class ApprovalTypes
    {
        /// <summary>
        /// An estimate whose margin or discount crosses a threshold, before it is sent.
        /// </summary>
        public const string Estimate = "Estimate";
    }
}
