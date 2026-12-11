using System.Security.Claims;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tickets.Services;

internal static class TicketLinkAccess
{
    internal static async Task<bool> CanSeeAsync(IServiceProvider services, ClaimsPrincipal user, RecordRef record, CancellationToken cancellationToken)
    {
        if (record.Kind == TicketsConstants.RecordKind)
        {
            return await services.GetRequiredService<ITicketService>().GetAsync(record.Id) is { } linked && await services.GetRequiredService<ITicketAccessService>().CanAsync(user, linked, TicketOperation.ViewAssigned, cancellationToken);
        }

        return services.GetService<IRecordDirectory>()?.GetSource(record.Kind) is { } source && await source.CanSearchAsync(user, cancellationToken);
    }
}
