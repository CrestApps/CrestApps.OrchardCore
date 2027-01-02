namespace CrestApps.OrchardCore.Inventory.Core.Services;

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
