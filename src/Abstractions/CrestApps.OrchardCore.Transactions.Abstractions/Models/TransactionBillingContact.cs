using CrestApps.OrchardCore.Customers.Models;

namespace CrestApps.OrchardCore.Transactions.Models;

/// <summary>
/// Someone to reach about paying a transaction.
/// </summary>
/// <param name="Owner">The user, or, for a contact who has no account on the site, a guest.</param>
/// <param name="Contact">The name and e-mail address of a guest; <see langword="null"/> for a user.</param>
public sealed record TransactionBillingContact(CustomerOwner Owner, ICustomerContact Contact = null);
