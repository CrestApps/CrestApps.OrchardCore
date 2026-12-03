namespace CrestApps.OrchardCore.Customers;

/// <summary>
/// The guest-order claim link: a signed-in user whose address isn't proved asks for it, it is e-mailed to the
/// address, and following it proves the address and adds the orders placed with it as a guest to the account.
/// </summary>
public static class GuestOrderClaimConstants
{
    /// <summary>
    /// The purpose the link's token is signed for. Only this purpose reads it.
    /// </summary>
    public const string TokenPurpose = "Customers.GuestClaim";

    /// <summary>
    /// The kind of the e-mail that carries the link, whose template the store can write.
    /// </summary>
    public const string EmailKind = "guest-order-claim";

    /// <summary>
    /// The attempt policy that limits how many links one user asks for.
    /// </summary>
    public const string UserAttemptPolicy = "customers-guest-claim-user";

    /// <summary>
    /// The attempt policy that limits how many links one network asks for.
    /// </summary>
    public const string NetworkAttemptPolicy = "customers-guest-claim-network";

    /// <summary>
    /// The rate limit group of the posts that ask for a link and confirm one.
    /// </summary>
    public const string RateLimitGroup = "guest-order-claim";

    /// <summary>
    /// The route that asks for a link.
    /// </summary>
    public const string RequestRouteName = "GuestOrderClaimRequest";

    /// <summary>
    /// The route the link opens.
    /// </summary>
    public const string ConfirmRouteName = "GuestOrderClaimConfirm";
}
