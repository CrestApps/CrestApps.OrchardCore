namespace CrestApps.OrchardCore.Invoicing.Services;

/// <summary>
/// Who acts in billing review.
/// </summary>
/// <param name="UserId">The user's id.</param>
/// <param name="UserName">The user's name, kept on the items' history.</param>
public sealed record BillingReviewer(string UserId, string UserName);
