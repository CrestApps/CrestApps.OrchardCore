using CrestApps.OrchardCore.Accounts.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Accounts.ViewModels;

/// <summary>
/// The Account Membership card of the user editor: the account the user signs in for, and their role in it.
/// </summary>
public class UserAccountMembershipViewModel
{
    /// <summary>
    /// Gets or sets the account's content item id, or <see langword="null"/> when the user belongs to no account.
    /// </summary>
    public string AccountContentItemId { get; set; }

    /// <summary>
    /// Gets or sets what the user may do for the account.
    /// </summary>
    public AccountMemberRole Role { get; set; }

    /// <summary>
    /// Gets or sets whether the card was on the submitted form. The account selector posts nothing when no account is
    /// chosen, so without this a form that never showed the card would read as "no account" and drop the membership.
    /// </summary>
    public bool Rendered { get; set; }

    /// <summary>
    /// Gets or sets the account's name.
    /// </summary>
    [BindNever]
    public string AccountDisplayText { get; set; }

    /// <summary>
    /// Gets or sets the account's contact the user is linked to by email, or none.
    /// </summary>
    [BindNever]
    public string ContactContentItemId { get; set; }
}
