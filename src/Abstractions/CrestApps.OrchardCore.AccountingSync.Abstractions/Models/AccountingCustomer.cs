namespace CrestApps.OrchardCore.AccountingSync.Models;

/// <summary>
/// A customer to find or create at the accounting package.
/// </summary>
public sealed class AccountingCustomer
{
    /// <summary>
    /// Gets or sets the site's party, such as <c>Account:{id}</c>.
    /// </summary>
    public string LocalId { get; set; }

    /// <summary>
    /// Gets or sets the name the customer is found or created by.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the billing e-mail address.
    /// </summary>
    public string Email { get; set; }

    /// <summary>
    /// Gets or sets the currency the customer is billed in.
    /// </summary>
    public string Currency { get; set; }
}
