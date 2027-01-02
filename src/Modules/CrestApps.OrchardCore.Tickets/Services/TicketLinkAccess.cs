using System.Security.Claims;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tickets.Models;

namespace CrestApps.OrchardCore.Tickets.Services;

/// <summary>
/// Tells which records a user may link a ticket to: a ticket they may view, or another record its kind lets them see.
/// </summary>
internal static class TicketLinkAccess
{
    /// <summary>
    /// Determines whether the user may link to a record.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="record">The record.</param>
    /// <param name="tickets">The ticket service.</param>
    /// <param name="access">The service that tells what a user may do with a ticket.</param>
    /// <param name="records">The kinds of record, or <see langword="null"/> when no module has any.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="true"/> when they may see it.</returns>
    public static async Task<bool> CanSeeAsync(
        ClaimsPrincipal user,
        RecordRef record,
        ITicketService tickets,
        ITicketAccessService access,
        IRecordDirectory records,
        CancellationToken cancellationToken)
    {
        if (record.IsEmpty)
        {
            return false;
        }

        if (string.Equals(record.Kind, TicketsConstants.RecordKind, StringComparison.OrdinalIgnoreCase))
        {
            return await tickets.GetAsync(record.Id) is { } linked && await access.CanAsync(user, linked, TicketOperation.ViewAssigned, cancellationToken);
        }

        return records?.GetSource(record.Kind) is { } source &&
            await source.CanSearchAsync(user, cancellationToken) &&
            await source.CanViewAsync(user, record.Id, cancellationToken);
    }
}
