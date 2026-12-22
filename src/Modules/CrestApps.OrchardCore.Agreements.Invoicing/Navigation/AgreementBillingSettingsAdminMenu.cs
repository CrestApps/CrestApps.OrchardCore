using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Navigation;

/// <summary>
/// Adds <b>Settings &gt; Agreements &gt; Billing</b>.
/// </summary>
public sealed class AgreementBillingSettingsAdminMenu : AdminNavigationProvider
{
    private static readonly RouteValueDictionary _settingsRouteValues = new()
    {
        { "area", "OrchardCore.Settings" },
        { "groupId", AgreementInvoicingConstants.SettingsGroupId },
    };

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementBillingSettingsAdminMenu"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AgreementBillingSettingsAdminMenu(IStringLocalizer<AgreementBillingSettingsAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder
            .Add(S["Settings"], settings => settings
                .Add(S["Agreements"], S["Agreements"].PrefixPosition(), agreements => agreements
                    .Add(S["Billing"], S["Billing"].PrefixPosition(), billing => billing
                        .Id("agreementBillingSettings")
                        .Action("Index", "Admin", _settingsRouteValues)
                        .Permission(AgreementInvoicingPermissions.ManageAgreementBillingSettings)
                        .LocalNav()
                    )
                )
            );

        return ValueTask.CompletedTask;
    }
}
