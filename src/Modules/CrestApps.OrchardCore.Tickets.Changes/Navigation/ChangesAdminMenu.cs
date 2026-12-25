using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Tickets.Changes.Navigation;

/// <summary>
/// Adds Changes and the Change Calendar to the Service Desk menu.
/// </summary>
internal sealed class ChangesAdminMenu : AdminNavigationProvider
{
    internal readonly IStringLocalizer S;

    public ChangesAdminMenu(IStringLocalizer<ChangesAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder.Add(S["Service desk"], S["Service desk"].PrefixPosition("6"), desk => desk
            .Add(S["Changes"], S["Changes"].PrefixPosition("1.7"), changes => changes
                .Id("ticketChanges")
                .Action("Index", "Changes", TicketsCmdbConstants.Features.Changes)
                .Permission(TicketsChangesPermissions.ViewChanges)
                .LocalNav())
            .Add(S["Change calendar"], S["Change calendar"].PrefixPosition("1.8"), calendar => calendar
                .Id("ticketChangeCalendar")
                .Action("Calendar", "Changes", TicketsCmdbConstants.Features.Changes)
                .Permission(TicketsChangesPermissions.ViewChanges)
                .LocalNav()));

        return ValueTask.CompletedTask;
    }
}
