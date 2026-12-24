using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrchardCore.Admin;

namespace CrestApps.OrchardCore.PaymentAuthorizations.ViewModels;

/// <summary>
/// The payment authorizations list.
/// </summary>
public class PaymentAuthorizationsIndexViewModel
{
    /// <summary>
    /// Gets or sets the search and filters.
    /// </summary>
    public PaymentAuthorizationsListOptions Options { get; set; } = new();

    /// <summary>
    /// Gets or sets the authorizations of the page.
    /// </summary>
    [BindNever]
    public AdminListContext<PaymentAuthorization> List { get; set; }

    /// <summary>
    /// Gets or sets the name of the payer the list is limited to, or <see langword="null"/>.
    /// </summary>
    [BindNever]
    public string PayerName { get; set; }

    /// <summary>
    /// Gets or sets whether the user may request an authorization.
    /// </summary>
    [BindNever]
    public bool CanManage { get; set; }
}
