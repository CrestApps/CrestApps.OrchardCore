namespace CrestApps.OrchardCore.AccountingSync;

static partial class AccountingSyncConstants
{
    /// <summary>
    /// The kinds of sync log entries: what was exported or imported. The kinds are open strings.
    /// </summary>
    public static class EntryKinds
    {
        /// <summary>
        /// An issued invoice, exported once.
        /// </summary>
        public const string Invoice = "Invoice";

        /// <summary>
        /// An issued credit note, exported once.
        /// </summary>
        public const string CreditNote = "CreditNote";

        /// <summary>
        /// The void of an invoice the sync sent, such as one replaced by another invoice: the package's copy is voided
        /// once, so it no longer counts in receivables and revenue.
        /// </summary>
        public const string InvoiceVoid = "InvoiceVoid";

        /// <summary>
        /// A check of the payments the accounting package recorded against a payment or an invoice; each payment found is
        /// recorded in the ledger once.
        /// </summary>
        public const string Payment = "Payment";

        /// <summary>
        /// The usage of a prepaid entitlement in a period, exported once so finance can release deferred revenue.
        /// </summary>
        public const string DeferredRevenueRelease = "DeferredRevenueRelease";
    }
}
