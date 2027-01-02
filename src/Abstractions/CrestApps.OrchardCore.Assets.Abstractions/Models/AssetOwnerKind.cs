namespace CrestApps.OrchardCore.Assets.Models;

/// <summary>
/// Who owns an asset.
/// </summary>
public enum AssetOwnerKind
{
    /// <summary>
    /// The business itself, such as its vans and tools.
    /// </summary>
    Internal,

    /// <summary>
    /// A customer who signs in: their installed base. The owner id is a user id (party kind <c>User</c>), not a
    /// Customers module record id; the stored name is kept so existing assets stay readable.
    /// </summary>
    Customer,

    /// <summary>
    /// A CRM account: a company or household customer.
    /// </summary>
    Account,

    /// <summary>
    /// A CRM contact.
    /// </summary>
    Contact,
}
