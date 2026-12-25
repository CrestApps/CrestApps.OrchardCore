namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// One reason a tenant purchase was refused, and the field it is about.
/// </summary>
/// <param name="Field">The name of the <see cref="TenantPurchaseRequest"/> property.</param>
/// <param name="Code">Why it was refused.</param>
/// <param name="Value">The value that was refused, for the message.</param>
public readonly record struct TenantPurchaseError(string Field, TenantPurchaseErrorCode Code, string Value = null);
