using CrestApps.OrchardCore.Learning.Programs.Models;
using CrestApps.OrchardCore.Learning.Programs.ViewModels;
using CrestApps.OrchardCore.Staff.Services;

namespace CrestApps.OrchardCore.Learning.Programs.Services;

/// <summary>
/// Reads the required learning of the people who report to someone, directly or not. The 'Team learning' page and its AI
/// tool share it, so neither shows anyone outside the manager's own reports.
/// </summary>
public sealed class TeamLearningReader
{
    private readonly IStaffMemberManager _staff;
    private readonly IStaffHierarchy _hierarchy;
    private readonly IRequiredLearningService _requiredLearning;
    private readonly RequiredLearningRules _rules;

    /// <summary>
    /// Initializes a new instance of the <see cref="TeamLearningReader"/> class.
    /// </summary>
    /// <param name="staff">The staff members.</param>
    /// <param name="hierarchy">Who reports to whom.</param>
    /// <param name="requiredLearning">The required learning service.</param>
    /// <param name="rules">Names what a rule requires.</param>
    public TeamLearningReader(
        IStaffMemberManager staff,
        IStaffHierarchy hierarchy,
        IRequiredLearningService requiredLearning,
        RequiredLearningRules rules)
    {
        _staff = staff;
        _hierarchy = hierarchy;
        _requiredLearning = requiredLearning;
        _rules = rules;
    }

    /// <summary>
    /// Reads the people who report to a user, with what is required of each.
    /// </summary>
    /// <param name="userId">The manager's user id.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The people, by name, or <see langword="null"/> when the user is not in the staff directory.</returns>
    public async Task<IReadOnlyList<TeamLearningRow>> ReadAsync(string userId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(userId) || await _staff.FindByUserIdAsync(userId, cancellationToken) is not { } manager)
        {
            return null;
        }

        var reports = (await _hierarchy.GetReportsAsync(manager.ItemId, includeIndirect: true, cancellationToken))
            .Where(member => !string.IsNullOrEmpty(member.UserId))
            .OrderBy(member => member.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
        var assignments = (await _requiredLearning.ListForUsersAsync(reports.Select(member => member.UserId).ToArray(), cancellationToken))
            .Where(assignment => assignment.State != RequiredLearningState.NotRequired)
            .ToLookup(assignment => assignment.UserId, StringComparer.Ordinal);
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        var rows = new List<TeamLearningRow>();

        foreach (var member in reports)
        {
            var items = new List<TeamLearningItem>();

            foreach (var assignment in assignments[member.UserId])
            {
                if (!names.TryGetValue(assignment.RequirementId, out var name))
                {
                    names[assignment.RequirementId] = name = await NameAsync(assignment.RequirementId, cancellationToken);
                }

                items.Add(new TeamLearningItem { Name = name, State = assignment.State, DueUtc = assignment.DueUtc, CompletedUtc = assignment.CompletedUtc });
            }

            rows.Add(new TeamLearningRow
            {
                UserId = member.UserId,
                Name = member.DisplayName,
                JobTitle = member.JobTitle,
                Items = items.OrderBy(item => item.State == RequiredLearningState.Overdue ? 0 : 1).ThenBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase).ToArray(),
            });
        }

        return rows;
    }

    private async Task<string> NameAsync(string requirementId, CancellationToken cancellationToken)
    {
        if (await _requiredLearning.FindByIdAsync(requirementId, cancellationToken) is not { } rule)
        {
            return requirementId;
        }

        var name = await _rules.GetTargetNameAsync(rule, cancellationToken);

        return string.IsNullOrEmpty(name) || name == rule.TargetId ? rule.Name : name;
    }
}
