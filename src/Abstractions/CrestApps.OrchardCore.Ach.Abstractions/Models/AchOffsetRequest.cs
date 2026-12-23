namespace CrestApps.OrchardCore.Ach.Models;

/// <summary>
/// The originator's own account that an offset entry balances a batch against.
/// </summary>
public sealed class AchOffsetRequest
{
    /// <summary>
    /// Gets or sets the routing number of the account, nine digits.
    /// </summary>
    public string RoutingNumber { get; set; }

    /// <summary>
    /// Gets or sets the account number.
    /// </summary>
    public string AccountNumber { get; set; }

    /// <summary>
    /// Gets or sets the kind of the account.
    /// </summary>
    public AchAccountType AccountType { get; set; }

    /// <summary>
    /// Gets or sets the name on the offset entry, usually the company name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the id on the offset entry; usually empty.
    /// </summary>
    public string IndividualId { get; set; }
}
