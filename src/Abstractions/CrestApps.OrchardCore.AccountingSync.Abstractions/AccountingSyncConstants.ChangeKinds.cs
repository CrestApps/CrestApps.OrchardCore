namespace CrestApps.OrchardCore.AccountingSync;

static partial class AccountingSyncConstants
{
    /// <summary>
    /// The kinds of changes an accounting webhook reports.
    /// </summary>
    public static class ChangeKinds
    {
        /// <summary>
        /// A payment was created or changed at the accounting package.
        /// </summary>
        public const string Payment = "Payment";

        /// <summary>
        /// An invoice was changed at the accounting package, such as by a payment applied to it.
        /// </summary>
        public const string Invoice = "Invoice";
    }
}
