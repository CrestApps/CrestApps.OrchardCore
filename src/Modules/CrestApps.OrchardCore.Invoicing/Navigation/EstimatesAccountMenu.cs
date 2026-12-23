using CrestApps.OrchardCore.Commerce;
using CrestApps.OrchardCore.Invoicing.Core;
using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Invoicing.Navigation;

/// <summary>
/// Adds the estimates sent to a customer to their account menu.
/// </summary>
public sealed class EstimatesAccountMenu : NamedNavigationProvider
{
    internal readonly IStringLocalizer S;

    public EstimatesAccountMenu(IStringLocalizer<EstimatesAccountMenu> stringLocalizer)
        : base(CommerceConstants.Account.MenuName)
    {
        S = stringLocalizer;
    }

    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder.Add(S["Estimates"], "38", estimates => estimates
            .Id("account-estimates")
            .AddClass("fa-solid fa-file-signature")
            .Url("~/my-estimates")
            .Permission(InvoicingPermissions.ViewOwnInvoices));

        return ValueTask.CompletedTask;
    }
}
