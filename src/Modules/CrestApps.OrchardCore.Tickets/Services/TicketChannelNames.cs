using CrestApps.OrchardCore.Tickets.Core.Services;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Tickets.Services;

/// <summary>
/// The names people read for the channels a ticket comes in through, instead of the stored values ("Agent", "Api"...).
/// A channel this module doesn't know (a channel module's own) shows as it is stored.
/// </summary>
internal static class TicketChannelNames
{
    /// <summary>
    /// Returns the name of a channel.
    /// </summary>
    /// <param name="S">The string localizer.</param>
    /// <param name="channel">The channel, as stored on the ticket.</param>
    /// <returns>Its name, or <see langword="null"/> when there is no channel.</returns>
    public static string Get(IStringLocalizer S, string channel)
        => channel switch
        {
            null or "" => null,
            TicketsConstants.Channels.Agent => S["Opened by an agent"],
            TicketsConstants.Channels.Portal => S["Customer portal"],
            TicketsConstants.Channels.Api => S["API"],
            TicketsConstants.Channels.Import => S["Import"],
            TicketsConstants.Channels.WebForm => S["Web form"],
            DefaultRecurringTicketService.Channel => S["Recurring schedule"],

            // The channels of the modules that open tickets: Tickets.Email, the workflow activities and RMM alerts.
            "Email" => S["Email"],
            "Workflow" => S["Workflow"],
            "Rmm" => S["RMM alert"],
            _ => channel,
        };
}
