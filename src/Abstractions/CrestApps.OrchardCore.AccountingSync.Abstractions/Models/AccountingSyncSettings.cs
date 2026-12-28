namespace CrestApps.OrchardCore.AccountingSync.Models;

/// <summary>
/// The connection of the site to its accounting package, kept in Settings &gt; Integrations &gt; Accounting. No
/// credential is kept here in clear text: the client id and secret are in a Data Connection, the refresh token is an
/// Orchard Core secret named here, and the webhook key is protected, or an Orchard Core secret named here.
/// </summary>
public sealed class AccountingSyncSettings
{
    /// <summary>
    /// Gets or sets the accounting provider the site syncs with, or <see langword="null"/> for none: nothing is exported.
    /// </summary>
    public string ProviderName { get; set; }

    /// <summary>
    /// Gets or sets the id of the HTTP API Data Connection that holds the OAuth client id and client secret of the app
    /// registered at the accounting package.
    /// </summary>
    public string ConnectionId { get; set; }

    /// <summary>
    /// Gets or sets the company (organization) at the accounting package the site syncs with.
    /// </summary>
    public string CompanyId { get; set; }

    /// <summary>
    /// Gets or sets the name of the Orchard Core text secret that holds the OAuth refresh token. The sync replaces it each
    /// time the accounting package issues a new one.
    /// </summary>
    public string RefreshTokenSecretName { get; set; }

    /// <summary>
    /// Gets or sets the key the accounting package signs its webhooks with, protected with the tenant's data protection
    /// keys (<see cref="AccountingSyncConstants.WebhookKeyProtectionPurpose"/>).
    /// </summary>
    public string WebhookKey { get; set; }

    /// <summary>
    /// Gets or sets the name of the Orchard Core secret that holds the webhook key. It wins over the protected value.
    /// </summary>
    public string WebhookKeySecretName { get; set; }

    /// <summary>
    /// Gets or sets whether invoices are exported when they are issued.
    /// </summary>
    public bool ExportInvoices { get; set; } = true;

    /// <summary>
    /// Gets or sets whether credit notes are exported when they are issued.
    /// </summary>
    public bool ExportCreditNotes { get; set; } = true;

    /// <summary>
    /// Gets or sets the first issue day of the documents that are exported. Documents issued before it are in the
    /// accounting package already, or are kept out of it; the settings page sets it to the day the provider is chosen.
    /// </summary>
    public DateOnly? ExportFrom { get; set; }

    /// <summary>
    /// Gets or sets whether payments recorded at the accounting package are brought to the site's invoices.
    /// </summary>
    public bool ImportPayments { get; set; } = true;

    /// <summary>
    /// Gets or sets the item at the accounting package that lines without an item mapping post to.
    /// </summary>
    public string DefaultItemId { get; set; }

    /// <summary>
    /// Gets or sets the item at the accounting package that the lines of prepaid entitlements (blocks of hours, retainers,
    /// top-ups) post to, so their revenue is deferred until it is used.
    /// </summary>
    public string DeferredRevenueItemId { get; set; }

    /// <summary>
    /// Gets or sets the deferred revenue (liability) account at the accounting package that a release of prepaid usage
    /// takes from.
    /// </summary>
    public string DeferredRevenueAccountId { get; set; }

    /// <summary>
    /// Gets or sets the revenue account at the accounting package that a release of prepaid usage moves to.
    /// </summary>
    public string RevenueAccountId { get; set; }

    /// <summary>
    /// Gets or sets whether the usage of prepaid agreements is exported once each period has ended.
    /// </summary>
    public bool ExportPrepaidUsage { get; set; }

    /// <summary>
    /// Returns whether an accounting provider is chosen.
    /// </summary>
    /// <returns>Whether a provider is chosen.</returns>
    public bool HasProvider()
        => !string.IsNullOrWhiteSpace(ProviderName);
}
