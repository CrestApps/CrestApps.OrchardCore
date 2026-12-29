using CrestApps.OrchardCore.Tickets.Models;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tickets.Changes.Services;

/// <summary>
/// Keeps, however a change is saved (the page, an import, a recipe, a workflow or a tool), who wrote its plan and
/// whether it is an approved standard change template. It remembers each change as it was loaded, compares it with what
/// is saved, and lets a change be a template only with an approval given through <see cref="Approve"/> in this scope or
/// one it already had for the same plan. So a template whose plan changes stops being one, and content that merely says
/// it is an approved template is not believed.
/// </summary>
public sealed class ChangePlanTracker
{
    private readonly Dictionary<string, SavedPlan> _saved = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ChangeTemplateApproval> _approvals = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Returns whether a change was loaded or saved in this scope.
    /// </summary>
    /// <param name="ticket">The change's ticket.</param>
    /// <returns><see langword="true"/> when it was.</returns>
    public bool Knows(ContentItem ticket)
    {
        ArgumentNullException.ThrowIfNull(ticket);

        return !string.IsNullOrEmpty(ticket.ContentItemId) && _saved.ContainsKey(ticket.ContentItemId);
    }

    /// <summary>
    /// Remembers a change as it is stored.
    /// </summary>
    /// <param name="ticket">The change's ticket.</param>
    /// <param name="part">The change.</param>
    public void Remember(ContentItem ticket, ChangePart part)
    {
        ArgumentNullException.ThrowIfNull(ticket);
        ArgumentNullException.ThrowIfNull(part);

        if (!string.IsNullOrEmpty(ticket.ContentItemId))
        {
            // A plan from before the site kept its writers was written by someone unknown.
            List<string> writers = part.PlanWriterIds is { Count: > 0 } || ChangePlan.IsBlank(part) ? [.. part.PlanWriterIds ?? []] : [string.Empty];

            _saved[ticket.ContentItemId] = new SavedPlan(ChangePlan.VersionOf(part), writers, ChangePlan.IsApprovedTemplate(part) ? part.TemplateApproval : null);
        }
    }

    /// <summary>
    /// Makes a change a standard change template, approved with the plan it has now. The caller has checked who approves
    /// it; the approval is kept when the change is saved in this scope.
    /// </summary>
    /// <param name="ticketId">The change's ticket.</param>
    /// <param name="part">The change.</param>
    /// <param name="approval">The approval; its plan version is set here.</param>
    public void Approve(string ticketId, ChangePart part, ChangeTemplateApproval approval)
    {
        ArgumentException.ThrowIfNullOrEmpty(ticketId);
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(approval);

        approval.PlanVersion = ChangePlan.VersionOf(part);
        part.IsTemplate = true;
        part.TemplateApproval = approval;
        _approvals[ticketId] = approval;
    }

    /// <summary>
    /// Settles, before a change is saved, who wrote its plan and whether it is a template.
    /// </summary>
    /// <param name="ticket">The change's ticket.</param>
    /// <param name="part">The change.</param>
    /// <param name="userId">The signed-in person, or <see langword="null"/> when the site saves it on its own.</param>
    public void Settle(ContentItem ticket, ChangePart part, string userId)
    {
        ArgumentNullException.ThrowIfNull(ticket);
        ArgumentNullException.ThrowIfNull(part);

        var id = ticket.ContentItemId ?? string.Empty;
        var saved = _saved.GetValueOrDefault(id);
        var version = ChangePlan.VersionOf(part);
        List<string> writers = [.. saved?.WriterIds ?? []];

        if (saved is null ? !ChangePlan.IsBlank(part) : !string.Equals(saved.Version, version, StringComparison.Ordinal))
        {
            // Writers are counted from the last approval on: what was written before it, someone else saw.
            if (saved?.Approval is not null)
            {
                writers.Clear();
            }

            // An unknown writer is kept as an empty id, so nobody approves a plan they may have written that way.
            if (!writers.Contains(userId ?? string.Empty, StringComparer.OrdinalIgnoreCase))
            {
                writers.Add(userId ?? string.Empty);
            }
        }

        var approval = _approvals.GetValueOrDefault(id) ?? saved?.Approval;

        part.PlanWriterIds = writers;
        part.TemplateApproval = part.IsTemplate ? approval : null;
        part.IsTemplate = ChangePlan.IsApprovedTemplate(part);

        if (!part.IsTemplate)
        {
            part.TemplateApproval = null;
        }

        Remember(ticket, part);
    }

    private sealed record SavedPlan(string Version, IReadOnlyList<string> WriterIds, ChangeTemplateApproval Approval);
}
