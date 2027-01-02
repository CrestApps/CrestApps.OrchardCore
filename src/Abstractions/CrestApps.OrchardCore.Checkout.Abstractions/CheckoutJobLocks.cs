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
    /// How long every job that shares the lock can hold it. The long ones stop before that, and go on in their next run.
    /// </summary>
    public static readonly TimeSpan Expiration = TimeSpan.FromMinutes(10);
}
