namespace CrestApps.OrchardCore.Checkout;

/// <summary>
/// The lock that jobs share because they complete, cancel or end what customers paid for, and change the same records
/// when they do: the customer's roles, memberships, purchases, subscriptions and booked places. The jobs of a tenant run at
/// the same time, so without it one would undo what another saved.
/// </summary>
public static class CheckoutJobLocks
{
    /// <summary>
    /// The name of the lock.
    /// </summary>
    public const string PaidOrders = "Checkout.PaidOrders";

    /// <summary>
    /// The longest a job that shares the lock can hold it.
    /// </summary>
    public static readonly TimeSpan Expiration = TimeSpan.FromMinutes(10);

    /// <summary>
    /// How long a job waits for the others: longer than two of them can hold the lock, so none skips its turn. Waiting
    /// doesn't pile up, since a job isn't queued again while its run waits.
    /// </summary>
    public static readonly TimeSpan Timeout = 2 * Expiration + TimeSpan.FromSeconds(30);
}
