using CrestApps.OrchardCore.AccountingSync.Models;

namespace CrestApps.OrchardCore.AccountingSync.Core.Services;

/// <summary>
/// The keys that name what a sync log entry is about, the names of the locks that keep each one once only, and the
/// reference a payment imported from the accounting package carries in the ledger.
/// </summary>
public static class AccountingSyncKeys
{
    /// <summary>
    /// Returns the key of the export of a document.
    /// </summary>
    /// <param name="providerName">The provider.</param>
    /// <param name="kind">The kind of document (<see cref="AccountingSyncConstants.EntryKinds"/>).</param>
    /// <param name="localId">The document's id.</param>
    /// <returns>The key.</returns>
    public static string Export(string providerName, string kind, string localId)
        => $"{providerName}:{kind}:{localId}";

    /// <summary>
    /// Returns the key of a check of the payments a change is about.
    /// </summary>
    /// <param name="providerName">The provider.</param>
    /// <param name="change">The change.</param>
    /// <returns>The key.</returns>
    public static string PaymentCheck(string providerName, AccountingWebhookChange change)
    {
        ArgumentNullException.ThrowIfNull(change);

        return $"{providerName}:{AccountingSyncConstants.EntryKinds.Payment}:{change.Kind}:{change.ExternalId}:{change.ChangeId}";
    }

    /// <summary>
    /// Returns the key of the release of one period of prepaid usage.
    /// </summary>
    /// <param name="providerName">The provider.</param>
    /// <param name="usageKey">The usage's key.</param>
    /// <returns>The key.</returns>
    public static string Release(string providerName, string usageKey)
        => $"{providerName}:{AccountingSyncConstants.EntryKinds.DeferredRevenueRelease}:{usageKey}";

    /// <summary>
    /// Returns the name of the lock that keeps one entry per key.
    /// </summary>
    /// <param name="key">The entry's key.</param>
    /// <returns>The lock's name.</returns>
    public static string QueueLock(string key)
        => $"AccountingSync:Queue:{key}";

    /// <summary>
    /// Returns the name of the lock that records a payment of the accounting package on an invoice once.
    /// </summary>
    /// <param name="providerName">The provider.</param>
    /// <param name="paymentId">The payment's id at the accounting package.</param>
    /// <param name="invoiceId">The site's invoice.</param>
    /// <returns>The lock's name.</returns>
    public static string PaymentLock(string providerName, string paymentId, string invoiceId)
        => $"AccountingSync:Payment:{providerName}:{paymentId}:{invoiceId}";

    /// <summary>
    /// Returns the reference the ledger keeps with a payment imported from the accounting package: the idempotency key
    /// that tells the payment is recorded already.
    /// </summary>
    /// <param name="providerName">The provider.</param>
    /// <param name="paymentId">The payment's id at the accounting package.</param>
    /// <returns>The reference.</returns>
    public static string PaymentReference(string providerName, string paymentId)
        => $"{AccountingSyncConstants.PaymentReferencePrefix}{providerName}:{paymentId}";

    /// <summary>
    /// Returns the id of the payment a ledger reference stands for, or <see langword="null"/> when the payment was not
    /// imported from the provider.
    /// </summary>
    /// <param name="providerName">The provider.</param>
    /// <param name="reference">The reference.</param>
    /// <returns>The payment's id at the accounting package.</returns>
    public static string PaymentIdOf(string providerName, string reference)
    {
        var prefix = PaymentReference(providerName, string.Empty);

        return reference?.StartsWith(prefix, StringComparison.Ordinal) == true && reference.Length > prefix.Length
            ? reference[prefix.Length..]
            : null;
    }
}
