using CrestApps.OrchardCore.Boards;
using CrestApps.OrchardCore.Boards.Models;
using CrestApps.OrchardCore.Boards.Services;
using CrestApps.OrchardCore.Tickets.Boards;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Tickets.Navigation;

/// <summary>
/// Adds the Service Desk menu: the tickets and boards, and the service desk's own setup (its site settings are under
/// Settings &gt; Service Desk, <see cref="TicketSettingsAdminMenu"/>).
/// </summary>
internal sealed class TicketsAdminMenu : AdminNavigationProvider
{
    private readonly ITicketAccessService _access;
    private readonly IServiceProvider _services;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketsAdminMenu"/> class.
    /// </summary>
    /// <param name="access">The ticket access service.</param>
    /// <param name="services">The services, for the boards and the boards each user pinned to the menu.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TicketsAdminMenu(ITicketAccessService access, IServiceProvider services, IHttpContextAccessor httpContextAccessor, IStringLocalizer<TicketsAdminMenu> stringLocalizer)
    {
        _access = access;
        _services = services;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override async ValueTask BuildAsync(NavigationBuilder builder)
    {
        // One Service Desk menu: the ticket list, for whoever may view the tickets of at least one desk (desk permissions
        // are dynamic, so a menu permission can't say it), and the service desk's own setup for whoever manages it. A user
        // with neither sees no Service Desk menu.
        var httpContext = _httpContextAccessor.HttpContext;
        var canViewTickets = httpContext is not null && (await _access.GetViewScopesAsync(httpContext.User, httpContext.RequestAborted)).Count > 0;
        var pinned = canViewTickets ? await PinnedBoardsAsync(httpContext) : [];

        builder.Add(S["Service desk"], S["Service desk"].PrefixPosition("6"), tickets =>
        {
            tickets
                .AddClass("service-desk")
                .AddClass("icon-class-fa-solid")
                .AddClass("icon-class-fa-headset")
                .Id("serviceDesk");

            if (canViewTickets)
            {
                tickets.Add(S["Tickets"], S["Tickets"].PrefixPosition("1"), list => list
                    .Id("ticketList")
                    .Action("Index", "Tickets", TicketsConstants.Features.Tickets)
                    .LocalNav());

                tickets.Add(S["Boards"], S["Boards"].PrefixPosition("1.5"), boards => boards
                    .Id("ticketBoards")
                    .Action("Index", "Boards", new RouteValueDictionary
                    {
                        { "area", BoardsConstants.Features.Boards },
                        { "source", TicketBoardSource.SourceKind },
                    })
                    .LocalNav());

                // The boards the user pinned, right after Boards (1.5) and before Desks (2), in the order pinned.
                for (var index = 0; index < pinned.Count; index++)
                {
                    var board = pinned[index];
                    var name = new LocalizedString(board.Name, board.Name);

                    tickets.Add(name, name.PrefixPosition($"1.5.{index + 1:D2}"), item => item
                        .Id("ticketBoard-" + board.ItemId)
                        .Action("Display", "Boards", new RouteValueDictionary
                        {
                            { "area", BoardsConstants.Features.Boards },
                            { "id", board.ItemId },
                        })
                        .LocalNav());
                }
            }

            tickets
                .Add(S["Desks"], S["Desks"].PrefixPosition("2"), desks => desks
                    .Id("ticketDesks")
                    .Action("Index", "TicketDesks", TicketsConstants.Features.Tickets)
                    .Permission(TicketsPermissions.ManageTicketSettings)
                    .LocalNav())
                .Add(S["Statuses"], S["Statuses"].PrefixPosition("3"), statuses => statuses
                    .Id("ticketStatuses")
                    .Action("Index", "TicketStatuses", TicketsConstants.Features.Tickets)
                    .Permission(TicketsPermissions.ManageTicketSettings)
                    .LocalNav())
                .Add(S["Priorities"], S["Priorities"].PrefixPosition("4"), priorities => priorities
                    .Id("ticketPriorities")
                    .Action("Index", "TicketPriorities", TicketsConstants.Features.Tickets)
                    .Permission(TicketsPermissions.ManageTicketSettings)
                    .LocalNav())
                .Add(S["Views"], S["Views"].PrefixPosition("5"), views => views
                    .Id("ticketViews")
                    .Action("Index", "TicketViews", TicketsConstants.Features.Tickets)
                    .Permission(TicketsPermissions.ManageTicketSettings)
                    .LocalNav());
        });
    }

    // The ticket boards the user pinned and may still see; a board they may no longer see, or one removed, is left out.
    // Boards is a dependency of Tickets, enabled by a migration on a site that had Tickets before; until it is, no board
    // is pinned.
    private async Task<List<Board>> PinnedBoardsAsync(HttpContext httpContext)
    {
        if (_services.GetService<IBoardPins>() is not { } pins || _services.GetService<IBoardService>() is not { } boards)
        {
            return [];
        }

        var pinned = await pins.GetAsync(httpContext.User, httpContext.RequestAborted);

        if (pinned is not { Count: > 0 })
        {
            return [];
        }

        var visible = (await boards.ListVisibleAsync(httpContext.User, TicketBoardSource.SourceKind, httpContext.RequestAborted)).ToDictionary(board => board.ItemId, StringComparer.Ordinal);

        return [.. pinned.Select(id => visible.GetValueOrDefault(id)).Where(board => board is not null).DistinctBy(board => board.ItemId)];
    }
}
