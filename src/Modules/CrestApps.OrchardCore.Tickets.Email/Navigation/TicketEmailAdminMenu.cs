using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Tickets.Email.Navigation;

/// <summary>
/// Adds the e-mail addresses mapped to desks to the Service Desk menu, beside the desks.
/// </summary>
internal sealed class TicketEmailAdminMenu : AdminNavigationProvider
{
    internal readonly IStringLocalizer S;

    public TicketEmailAdminMenu(IStringLocalizer<TicketEmailAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder.Add(S["Service desk"], S["Service desk"].PrefixPosition("6"), serviceDesk => serviceDesk
            .Add(S["E-mail addresses"], S["E-mail addresses"].PrefixPosition("2.5"), addresses => addresses
                .Id("ticketEmailAddresses")
                .Action("Index", "TicketEmailAddresses", TicketsEmailConstants.Feature)
                .Permission(TicketsPermissions.ManageTicketSettings)
                .LocalNav()));

        return ValueTask.CompletedTask;
    }
}
