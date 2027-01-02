namespace CrestApps.OrchardCore.AccountingSync;

/// <summary>
/// The constants of accounting sync.
/// </summary>
public static partial class AccountingSyncConstants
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
}
