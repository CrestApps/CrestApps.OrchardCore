using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Customers.ViewModels;

/// <summary>
/// The page a guest-order claim link opens.
/// </summary>
public class GuestOrderClaimViewModel
{
    /// <summary>
    /// Gets or sets the link's token.
    /// </summary>
    public string Token { get; set; }

    /// <summary>
    /// Gets or sets the password typed to confirm, for an account that has one.
    /// </summary>
    public string Password { get; set; }

    /// <summary>
    /// Gets or sets the address being confirmed.
    /// </summary>
    [BindNever]
    public string Email { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the page asks for the account's password.
    /// </summary>
    [BindNever]
    public bool AsksPassword { get; set; }

    /// <summary>
    /// Gets or sets the external sign-ins confirming removes, by provider name.
    /// </summary>
    [BindNever]
    public IReadOnlyList<string> RemovedLogins { get; set; } = [];

    /// <summary>
    /// Gets or sets how many passkeys confirming removes.
    /// </summary>
    [BindNever]
    public int RemovedPasskeys { get; set; }

    /// <summary>
    /// Gets or sets the "Confirm it's you" page, for an account the link can't confirm; otherwise <see langword="null"/>.
    /// </summary>
    [BindNever]
    public string ConfirmationPageUrl { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the account must confirm on the "Confirm it's you" page instead.
    /// </summary>
    [BindNever]
    public bool NeedsConfirmationPage { get; set; }
}
