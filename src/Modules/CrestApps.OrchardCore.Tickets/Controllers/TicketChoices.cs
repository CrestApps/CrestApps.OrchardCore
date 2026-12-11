using System.Security.Claims;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Teams.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tickets.Controllers;

internal static class TicketChoices
{
    internal static async Task<List<TicketView>> VisibleViewsAsync(IServiceProvider services, ICatalog<TicketView> views, string userId, CancellationToken cancellationToken)
    {
        var teams = services.GetService<ITeamMembershipService>() is { } memberships && !string.IsNullOrEmpty(userId)
            ? (await memberships.GetMembershipsAsync(userId, cancellationToken: cancellationToken)).Select(member => member.TeamId).ToHashSet(StringComparer.Ordinal)
            : [];

        return [.. (await views.GetAllAsync(cancellationToken))
            .Where(view => (string.IsNullOrEmpty(view.OwnerId) && string.IsNullOrEmpty(view.SharedWithTeamId))
                || view.OwnerId == userId
                || (!string.IsNullOrEmpty(view.SharedWithTeamId) && teams.Contains(view.SharedWithTeamId)))
            .OrderBy(view => view.Order)
            .ThenBy(view => view.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    internal static async Task<IReadOnlyList<string>> ApplyTemplateAsync(ITicketAccessService access, ITicketService tickets,
        ClaimsPrincipal user, ContentItem ticket, TicketReplyTemplate template, bool statusAlreadySet, TicketActor actor, CancellationToken cancellationToken)
    {
        var canEdit = await access.CanAsync(user, ticket, TicketOperation.Edit, cancellationToken);
        var canAssign = await access.CanAsync(user, ticket, TicketOperation.Assign, cancellationToken);
        var update = new TicketUpdate
        {
            StatusId = canEdit && !statusAlreadySet ? template.StatusId : null,
            PriorityId = canEdit ? template.PriorityId : null,
            TeamId = canAssign ? template.TeamId : null,
        };

        if (update.StatusId is null && update.PriorityId is null && update.TeamId is null)
        {
            return [];
        }

        var result = await tickets.UpdateAsync(ticket.ContentItemId, update, actor, cancellationToken);

        return [.. result.Errors];
    }
}
