namespace CrestApps.OrchardCore.AccountingSync;

/// <summary>
/// The constants of accounting sync.
/// </summary>
public static class AccountingSyncConstants
{
    /// <summary>
    /// The YesSql collection of the mappings.
    /// </summary>
    public const string CollectionName = "AccountingSync";

    /// <summary>
    /// The YesSql collection of the sync log, which is also the leased work queue of the sync.
    /// </summary>
    public const string LogCollectionName = "AccountingSyncLog";

    /// <summary>
    /// The site settings group of Settings &gt; Integrations &gt; Accounting.
    /// </summary>
    public const string SettingsGroupId = "accounting";

    /// <summary>
    /// The data protection purpose of the webhook key kept in the settings.
    /// </summary>
    public const string WebhookKeyProtectionPurpose = "CrestApps.OrchardCore.AccountingSync.WebhookKey";

    /// <summary>
    /// The name of the handler of the provider webhook inbox that turns accounting webhooks into imports.
    /// </summary>
    public const string WebhookHandlerName = "AccountingSync";

    /// <summary>
    /// The path the accounting packages post their webhooks to, followed by the provider's technical name.
    /// </summary>
    public const string WebhookRoutePrefix = "accounting-sync/webhooks";

    /// <summary>
    /// The HMAC-SHA256 scheme, base64 encoded, the accounting packages sign their webhooks with.
    /// </summary>
    public const string HmacSha256Base64Scheme = "hmac-sha256-base64";

    /// <summary>
    /// The prefix of the reference a payment imported from the accounting package carries in the ledger.
    /// </summary>
    public const string PaymentReferencePrefix = "accounting:";

    /// <summary>
    /// The most issued documents without an entry that are queued at once; the next run goes on with the rest.
    /// </summary>
    public const int MaxMissedDocumentsPerRun = 500;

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

    /// <summary>
    /// The kinds of mappings: which kind of the site's records a mapping links to the accounting package.
    /// </summary>
    public static class MappingKinds
    {
        /// <summary>
        /// A customer: the party an invoice is billed to (<c>Account:{id}</c>).
        /// </summary>
        public const string Customer = "Customer";

        /// <summary>
        /// An item: a product (by id), or a kind of line (<c>kind:{DocumentLineKind}</c>).
        /// </summary>
        public const string Item = "Item";

        /// <summary>
        /// A tax code: a tax category code of the site.
        /// </summary>
        public const string TaxCode = "TaxCode";
    }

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

    /// <summary>
    /// The recipe step names.
    /// </summary>
    public static class RecipeSteps
    {
        /// <summary>
        /// The step that creates or updates mappings.
        /// </summary>
        public const string Mappings = "AccountingMappings";
    }
}
