using System.Security.Claims;
using CrestApps.Core;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Tickets.Changes.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tickets.Changes.Approvals;

/// <summary>
/// The conditions a policy of the Change approval type is chosen by: the change types and the risks it serves. Empty
/// serves every type or every risk.
/// </summary>
public sealed class ChangePolicyConditions
{
    /// <summary>
    /// Gets or sets the change types the policy serves.
    /// </summary>
    public List<ChangeType> ChangeTypes { get; set; } = [];

    /// <summary>
    /// Gets or sets the risks the policy serves.
    /// </summary>
    public List<ChangeRisk> Risks { get; set; } = [];

    /// <summary>
    /// Returns whether the conditions serve a change.
    /// </summary>
    /// <param name="type">The change's type.</param>
    /// <param name="risk">The change's risk.</param>
    /// <returns><see langword="true"/> when they do.</returns>
    public bool Serves(ChangeType type, ChangeRisk risk)
        => (ChangeTypes is not { Count: > 0 } || ChangeTypes.Contains(type)) && (Risks is not { Count: > 0 } || Risks.Contains(risk));
}

/// <summary>
/// The Change approval type: a policy is chosen by the change's type and risk (a CAB is a team and a policy whose
/// stages name the team), the people who decide must be able to view the change's ticket, and the decision moves the
/// change: approved, rejected, or, for an emergency change already implemented, recorded for its review.
/// </summary>
internal sealed class ChangeApprovalTypeHandler : ApprovalTypeHandlerBase
{
    private readonly Lazy<ChangeService> _changes;
    private readonly Lazy<ITicketAccessService> _access;
    private readonly Lazy<ITicketService> _tickets;
    private readonly IOptions<AdminOptions> _adminOptions;

    internal readonly IStringLocalizer S;

    public ChangeApprovalTypeHandler(
        Lazy<ChangeService> changes,
        Lazy<ITicketAccessService> access,
        Lazy<ITicketService> tickets,
        IOptions<AdminOptions> adminOptions,
        IStringLocalizer<ChangeApprovalTypeHandler> stringLocalizer)
    {
        _changes = changes;
        _access = access;
        _tickets = tickets;
        _adminOptions = adminOptions;
        S = stringLocalizer;
    }

    public override async Task RequestingAsync(ApprovalRequestingContext context, CancellationToken cancellationToken = default)
    {
        if (await FindChangeAsync(context.Submission.SubjectId) is not { } ticket)
        {
            context.Refuse(S["The change doesn't exist."]);

            return;
        }

        var prefix = _adminOptions?.Value.AdminUrlPrefix ?? "Admin";

        context.Request.SubjectUrl ??= $"~/{prefix.Trim('/')}/ticket/{ticket.ContentItemId}";
    }

    public override async Task<bool> MatchesAsync(ApprovalPolicy policy, ApprovalSubmission submission, CancellationToken cancellationToken = default)
    {
        if (await FindChangeAsync(submission.SubjectId) is not { } ticket)
        {
            return false;
        }

        var change = ticket.GetOrCreate<ChangePart>();

        return !policy.TryGet<ChangePolicyConditions>(out var conditions) || conditions.Serves(change.Type, change.Risk);
    }

    public override async Task<bool> CanAccessAsync(ApprovalRequest request, ClaimsPrincipal user, CancellationToken cancellationToken = default)
        => await FindChangeAsync(request.SubjectId) is { } ticket
            && await _access.Value.CanAsync(user, ticket, TicketOperation.ViewAssigned, cancellationToken);

    public override async Task ApprovedAsync(ApprovalRequest request, CancellationToken cancellationToken = default)
        => await _changes.Value.ApprovalDecidedAsync(request.SubjectId, approved: true, cancellationToken);

    public override async Task RejectedAsync(ApprovalRequest request, CancellationToken cancellationToken = default)
        => await _changes.Value.ApprovalDecidedAsync(request.SubjectId, approved: false, cancellationToken);

    public override async Task<string> GetSubjectDisplayAsync(ApprovalRequest request, CancellationToken cancellationToken = default)
        => await FindChangeAsync(request?.SubjectId) is { } ticket
            ? $"{ticket.GetOrCreate<TicketPart>().Number} {ticket.DisplayText}".Trim()
            : request?.Title;

    private async Task<ContentItem> FindChangeAsync(string ticketId)
        => string.IsNullOrEmpty(ticketId)
            ? null
            : await _tickets.Value.GetAsync(ticketId) is { } ticket && ticket.Has<ChangePart>() ? ticket : null;
}
