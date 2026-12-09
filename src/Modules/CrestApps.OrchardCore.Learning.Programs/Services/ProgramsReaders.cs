using CrestApps.OrchardCore.Learning.Programs.Core;
using CrestApps.OrchardCore.Learning.Programs.Models;
using CrestApps.OrchardCore.Staff.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Learning.Programs.Services;

/// <summary>
/// One piece of required learning of a person: what is required, its state and when it is due.
/// </summary>
/// <param name="Assignment">The person's assignment.</param>
/// <param name="Name">The title of what is required.</param>
/// <param name="TargetKind">What is required: Course, LearningPath or CertificationPath.</param>
/// <param name="TargetId">The id of the course or path.</param>
public sealed record RequiredLearningItem(RequiredLearningAssignment Assignment, string Name, string TargetKind, string TargetId);

/// <summary>
/// One person who reports to a manager, with their required learning, overdue first.
/// </summary>
/// <param name="UserId">The person's user id.</param>
/// <param name="Name">The person's name.</param>
/// <param name="JobTitle">The person's job title.</param>
/// <param name="Items">The person's required learning.</param>
public sealed record TeamLearningMember(string UserId, string Name, string JobTitle, IReadOnlyList<RequiredLearningItem> Items);

/// <summary>
/// A manager's view of the required learning of the people who report to them.
/// </summary>
/// <param name="IsManager">Whether the user is a staff member (anyone may have reports).</param>
/// <param name="Members">The people who report to them, directly or not, by name.</param>
public sealed record TeamLearningReport(bool IsManager, IReadOnlyList<TeamLearningMember> Members);

/// <summary>
/// One learning path a person is on.
/// </summary>
/// <param name="Progress">The person's progress.</param>
/// <param name="Path">The path.</param>
/// <param name="StageCount">How many stages the path has.</param>
public sealed record LearnerPathItem(LearningPathProgress Progress, ContentItem Path, int StageCount);

/// <summary>
/// Reads the required learning of the people who report to a manager, as the Team learning page shows it: everyone
/// reporting to them, directly or not, with each piece of required learning, its state and due date, overdue first.
/// </summary>
public sealed class TeamLearningReader
{
    private readonly IStaffMemberManager _staff;
    private readonly IStaffHierarchy _hierarchy;
    private readonly IRequiredLearningService _requiredLearning;
    private readonly IEnumerable<IRequiredLearningTarget> _targets;

    /// <summary>
    /// Initializes a new instance of the <see cref="TeamLearningReader"/> class.
    /// </summary>
    public TeamLearningReader(
        IStaffMemberManager staff,
        IStaffHierarchy hierarchy,
        IRequiredLearningService requiredLearning,
        IEnumerable<IRequiredLearningTarget> targets)
    {
        _staff = staff;
        _hierarchy = hierarchy;
        _requiredLearning = requiredLearning;
        _targets = targets;
    }

    /// <summary>
    /// Reads the required learning of the people who report to a manager.
    /// </summary>
    /// <param name="userId">The manager's user id.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The report; it is empty when the user is not a staff member.</returns>
    public async Task<TeamLearningReport> ReadAsync(string userId, CancellationToken cancellationToken = default)
    {
        var me = string.IsNullOrEmpty(userId) ? null : await _staff.FindByUserIdAsync(userId, cancellationToken);

        if (me is null)
        {
            return new TeamLearningReport(false, []);
        }

        var reports = (await _hierarchy.GetReportsAsync(me.ItemId, includeIndirect: true, cancellationToken))
            .Where(member => !string.IsNullOrEmpty(member.UserId))
            .ToArray();
        var assignments = (await _requiredLearning.ListForUsersAsync(reports.Select(member => member.UserId).ToArray(), cancellationToken))
            .Where(assignment => assignment.State != RequiredLearningState.NotRequired)
            .ToLookup(assignment => assignment.UserId, StringComparer.Ordinal);
        var rules = new Dictionary<string, LearningRequirement>(StringComparer.Ordinal);
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        var members = new List<TeamLearningMember>();

        foreach (var member in reports.OrderBy(member => member.DisplayName, StringComparer.CurrentCultureIgnoreCase))
        {
            var items = new List<RequiredLearningItem>();

            foreach (var assignment in assignments[member.UserId])
            {
                if (!rules.TryGetValue(assignment.RequirementId, out var rule))
                {
                    rule = await _requiredLearning.FindByIdAsync(assignment.RequirementId, cancellationToken);
                    rules[assignment.RequirementId] = rule;
                }

                if (!names.TryGetValue(assignment.RequirementId, out var name))
                {
                    name = await RequiredLearningNames.GetAsync(_targets, rule, cancellationToken) ?? assignment.RequirementId;
                    names[assignment.RequirementId] = name;
                }

                items.Add(new RequiredLearningItem(assignment, name, rule?.TargetKind, rule?.TargetId));
            }

            members.Add(new TeamLearningMember(
                member.UserId,
                member.DisplayName,
                member.JobTitle,
                items.OrderBy(item => item.Assignment.State == RequiredLearningState.Overdue ? 0 : 1).ThenBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase).ToArray()));
        }

        return new TeamLearningReport(true, members);
    }
}

/// <summary>
/// Reads the signed-in learner's own required learning and learning paths, as the My required learning page shows them.
/// </summary>
public sealed class MyRequiredLearningReader
{
    private readonly ILearningPathService _paths;
    private readonly IContentManager _contentManager;
    private readonly IServiceProvider _services;

    /// <summary>
    /// Initializes a new instance of the <see cref="MyRequiredLearningReader"/> class.
    /// </summary>
    public MyRequiredLearningReader(ILearningPathService paths, IContentManager contentManager, IServiceProvider services)
    {
        _paths = paths;
        _contentManager = contentManager;
        _services = services;
    }

    /// <summary>
    /// Lists what is required of the learner, open first and then by due date. Empty when Required Learning is off.
    /// </summary>
    /// <param name="userId">The learner's user id.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The required learning.</returns>
    public async Task<IReadOnlyList<RequiredLearningItem>> ListRequiredAsync(string userId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(userId) || _services.GetService<IRequiredLearningService>() is not { } requiredLearning)
        {
            return [];
        }

        var targets = _services.GetServices<IRequiredLearningTarget>().ToArray();
        var required = new List<RequiredLearningItem>();

        foreach (var assignment in (await requiredLearning.ListForUsersAsync([userId], cancellationToken)).Where(assignment => assignment.State != RequiredLearningState.NotRequired))
        {
            var rule = await requiredLearning.FindByIdAsync(assignment.RequirementId, cancellationToken);

            if (rule is null)
            {
                continue;
            }

            required.Add(new RequiredLearningItem(assignment, await RequiredLearningNames.GetAsync(targets, rule, cancellationToken), rule.TargetKind, rule.TargetId));
        }

        return required
            .OrderBy(item => item.Assignment.IsOpen ? 0 : 1)
            .ThenBy(item => item.Assignment.DueUtc ?? DateTime.MaxValue)
            .ToArray();
    }

    /// <summary>
    /// Lists the learning paths the learner is on, in progress first and then by title.
    /// </summary>
    /// <param name="userId">The learner's user id.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The paths.</returns>
    public async Task<IReadOnlyList<LearnerPathItem>> ListPathsAsync(string userId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(userId))
        {
            return [];
        }

        var paths = new List<LearnerPathItem>();

        foreach (var progress in await _paths.ListForUserAsync(userId, cancellationToken))
        {
            var path = await _contentManager.GetAsync(progress.PathId, VersionOptions.Published);

            if (path is null || !path.TryGet<LearningPathPart>(out var part))
            {
                continue;
            }

            paths.Add(new LearnerPathItem(progress, path, LearningPathRules.Stages(part).Count));
        }

        return paths
            .OrderBy(item => item.Progress.State)
            .ThenBy(item => item.Path.DisplayText, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
    }
}

/// <summary>
/// Names a rule by what it requires: the title of its course or path, or else the rule's own name.
/// </summary>
internal static class RequiredLearningNames
{
    public static async Task<string> GetAsync(IEnumerable<IRequiredLearningTarget> targets, LearningRequirement rule, CancellationToken cancellationToken)
    {
        if (rule is null)
        {
            return null;
        }

        var target = targets.FirstOrDefault(candidate => candidate.Kind == rule.TargetKind);

        return target is null ? rule.Name : await target.GetDisplayTextAsync(rule.TargetId, cancellationToken) ?? rule.Name;
    }
}
