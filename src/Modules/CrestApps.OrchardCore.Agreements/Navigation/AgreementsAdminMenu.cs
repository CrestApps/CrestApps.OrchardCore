using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Agreements.Navigation;

/// <summary>
/// Adds Agreements to the Content menu.
/// </summary>
public sealed class AgreementsAdminMenu : AdminNavigationProvider
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgreementsAdminMenu"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AgreementsAdminMenu(IStringLocalizer<AgreementsAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        // Agreements are records about accounts that several modules use (tickets, field service), so they sit under
        // Content, like Teams, rather than at the top of the menu or under one of the modules that read them.
        // The id and position are Orchard's Contents menu's, so the items merge with it; without the Contents feature, this
        // module's NavigationItemText-content.Id view gives the menu Orchard's icon.
        builder.Add(S["Content"], NavigationConstants.AdminMenuContentPosition, content => content
            .AddClass("content")
            .Id("content")
            .Add(S["Agreements"], S["Agreements"].PrefixPosition(), agreements => agreements
                .Id("agreements")
                .Add(S["Agreements"], "1", list => list
                    .Id("agreementsList")
                    .Action("Index", "Agreements", AgreementsConstants.Features.Agreements)
                    .Permission(AgreementsPermissions.ViewAccountAgreements)
                    .LocalNav())
                .Add(S["Types"], "2", types => types
                    .Id("agreementTypes")
                    .Action("Index", "AgreementTypes", AgreementsConstants.Features.Agreements)
                    .Permission(AgreementsPermissions.ManageAgreementTypes)
                    .LocalNav())));

        return ValueTask.CompletedTask;
    }
}
