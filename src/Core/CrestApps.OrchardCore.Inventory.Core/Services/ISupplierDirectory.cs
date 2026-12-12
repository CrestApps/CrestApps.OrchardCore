namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// The suppliers stock is bought from: accounts with a supplier part. Registered by the Purchase Orders feature when
/// the Accounts feature is on; without it, a purchase order names its supplier as text only.
/// </summary>
public interface ISupplierDirectory
{
    /// <summary>
    /// Lists the suppliers by name.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The suppliers.</returns>
    Task<IReadOnlyList<SupplierInfo>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds a supplier by its account.
    /// </summary>
    /// <param name="accountId">The account's content item id.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The supplier, or <see langword="null"/> when the account is not a published supplier.</returns>
    Task<SupplierInfo> FindAsync(string accountId, CancellationToken cancellationToken = default);
}

/// <summary>
/// A supplier, as purchase orders and requisitions read it.
/// </summary>
/// <param name="AccountId">The account's content item id.</param>
/// <param name="Name">The account's name.</param>
/// <param name="SupplierCode">The business's code for the supplier.</param>
/// <param name="OrderEmail">Where purchase orders are sent.</param>
/// <param name="LeadTimeDays">How many days the supplier usually takes to deliver.</param>
/// <param name="Currency">The currency the supplier prices in.</param>
public sealed record SupplierInfo(string AccountId, string Name, string SupplierCode, string OrderEmail, int? LeadTimeDays, string Currency);
