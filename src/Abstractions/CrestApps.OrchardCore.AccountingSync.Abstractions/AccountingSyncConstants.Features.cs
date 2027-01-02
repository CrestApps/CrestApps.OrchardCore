namespace CrestApps.OrchardCore.AccountingSync;

static partial class AccountingSyncConstants
{
    /// <summary>
    /// The feature identifiers.
    /// </summary>
    public static class Features
    {
        /// <summary>
        /// The accounting sync engine, its mappings, log and settings.
        /// </summary>
        public const string AccountingSync = "CrestApps.OrchardCore.AccountingSync";

        /// <summary>
        /// The provider of QuickBooks Online.
        /// </summary>
        public const string QuickBooksOnline = "CrestApps.OrchardCore.AccountingSync.QuickBooksOnline";

        /// <summary>
        /// The provider of Xero.
        /// </summary>
        public const string Xero = "CrestApps.OrchardCore.AccountingSync.Xero";
    }
}
