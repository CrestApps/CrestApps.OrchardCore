using System.Globalization;
using CrestApps.OrchardCore.PersonalData;
using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.Projects.Models;

namespace CrestApps.OrchardCore.Projects.Services;

/// <summary>
/// A person's part in projects in a personal data request: an export lists the projects they manage or are on the team
/// of, and the change orders they decided, such as a customer in the portal; an erasure replaces their name on those
/// decisions, scrubs them from the decision note and from the health comment of their projects. Who is on a project
/// stays, by user id, because time, budgets and billing are worked out from it.
/// </summary>
internal sealed class ProjectPersonalDataContributor : IPersonalDataContributor
{
    public const string ProjectKind = "Project";

    public const string ChangeOrderDecisionKind = "ChangeOrderDecision";

    // A privacy request reads at most this many decided change orders.
    private const int MaxChangeOrders = 10_000;

    private readonly ProjectStore _projects;
    private readonly ChangeOrderStore _changeOrders;

    public ProjectPersonalDataContributor(ProjectStore projects, ChangeOrderStore changeOrders)
    {
        _projects = projects;
        _changeOrders = changeOrders;
    }

    public async Task ExportAsync(PersonalDataExportContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        foreach (var project in await ListProjectsAsync(context.Subject, cancellationToken))
        {
            var record = context.Add(ProjectKind, project.ItemId, $"{project.Number} {project.Name}".Trim(), project.CreatedUtc);

            record.Fields[nameof(Project.Number)] = project.Number;
            record.Fields[nameof(Project.Name)] = project.Name;
            record.Fields[nameof(Project.Status)] = project.Status.ToString();
            record.Fields["Role"] = context.Subject.IsUser(project.ManagerUserId) ? "Manager" : "Member";
            record.Fields[nameof(Project.HealthComment)] = context.Subject.IsMentionedIn(project.HealthComment) ? project.HealthComment : null;
        }

        foreach (var changeOrder in await ListDecisionsAsync(context.Subject, cancellationToken))
        {
            var record = context.Add(ChangeOrderDecisionKind, changeOrder.ItemId, $"{changeOrder.Number} {changeOrder.Title}".Trim(), changeOrder.CreatedUtc);

            record.Fields[nameof(ChangeOrder.ProjectId)] = changeOrder.ProjectId;
            record.Fields[nameof(ChangeOrder.Status)] = changeOrder.Status.ToString();
            record.Fields[nameof(ChangeOrder.DecidedBy)] = changeOrder.DecidedBy;
            record.Fields[nameof(ChangeOrder.DecidedUtc)] = changeOrder.DecidedUtc?.ToString("O", CultureInfo.InvariantCulture);
            record.Fields[nameof(ChangeOrder.DecisionNote)] = changeOrder.DecisionNote;
        }
    }

    public async Task AnonymizeAsync(PersonalDataAnonymizeContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        foreach (var project in await ListProjectsAsync(context.Subject, cancellationToken))
        {
            if (!context.Subject.IsMentionedIn(project.HealthComment))
            {
                continue;
            }

            project.HealthComment = context.Scrub(project.HealthComment);

            await _projects.UpdateAsync(project, cancellationToken);
            context.Result.Count(ProjectKind);
        }

        foreach (var changeOrder in await ListDecisionsAsync(context.Subject, cancellationToken))
        {
            changeOrder.DecidedBy = context.ReplaceName(changeOrder.DecidedBy);
            changeOrder.DecisionNote = context.Scrub(changeOrder.DecisionNote);

            await _changeOrders.UpdateAsync(changeOrder, cancellationToken);
            context.Result.Count(ChangeOrderDecisionKind);
        }
    }

    private async Task<IReadOnlyList<Project>> ListProjectsAsync(PersonalDataSubject subject, CancellationToken cancellationToken)
    {
        var projects = new Dictionary<string, Project>(StringComparer.Ordinal);

        foreach (var userId in subject.UserIds)
        {
            foreach (var projectId in await _projects.ListMemberProjectIdsAsync(userId, cancellationToken))
            {
                if (!projects.ContainsKey(projectId) && await _projects.FindByIdAsync(projectId, cancellationToken) is { } project)
                {
                    projects[projectId] = project;
                }
            }
        }

        return [.. projects.Values.OrderBy(project => project.CreatedUtc)];
    }

    // A change order keeps the name (or, without one, the user id) of who decided it, not an index of it, so the decided
    // ones are read and matched to the person.
    private async Task<IReadOnlyList<ChangeOrder>> ListDecisionsAsync(PersonalDataSubject subject, CancellationToken cancellationToken)
    {
        if (subject.UserIds.Count == 0 && subject.Names.Count == 0)
        {
            return [];
        }

        return [.. (await _changeOrders.ListDecidedAsync(MaxChangeOrders, cancellationToken))
            .Where(changeOrder => !string.IsNullOrWhiteSpace(changeOrder.DecidedBy)
                && (subject.IsUser(changeOrder.DecidedBy) || subject.Names.Contains(changeOrder.DecidedBy.Trim(), StringComparer.OrdinalIgnoreCase)))];
    }
}
