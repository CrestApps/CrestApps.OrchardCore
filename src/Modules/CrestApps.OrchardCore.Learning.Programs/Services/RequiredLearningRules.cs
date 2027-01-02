using CrestApps.OrchardCore.FileStorage;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Programs.Models;
using CrestApps.OrchardCore.Learning.Programs.ViewModels;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Learning.Programs.Services;

/// <summary>
/// Reads, changes and deletes required learning rules in the words people use, such as user names. The rule's page and
/// its AI record kind share it, so both accept and refuse the same values.
/// </summary>
public sealed class RequiredLearningRules
{
    private const int EvidencePageSize = 500;

    private readonly IRequiredLearningService _requiredLearning;
    private readonly IEnumerable<IRequiredLearningTarget> _targets;
    private readonly IUserAudienceService _audiences;
    private readonly LearnerUserLookup _users;
    private readonly IProtectedFileStore<RequiredLearningEvidence> _files;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="RequiredLearningRules"/> class.
    /// </summary>
    /// <param name="requiredLearning">The required learning service.</param>
    /// <param name="targets">The kinds of learning a rule can require.</param>
    /// <param name="audiences">The user audiences.</param>
    /// <param name="users">Finds people by user name.</param>
    /// <param name="files">The evidence of exemptions.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public RequiredLearningRules(
        IRequiredLearningService requiredLearning,
        IEnumerable<IRequiredLearningTarget> targets,
        IUserAudienceService audiences,
        LearnerUserLookup users,
        IProtectedFileStore<RequiredLearningEvidence> files,
        IStringLocalizer<RequiredLearningRules> stringLocalizer)
    {
        _requiredLearning = requiredLearning;
        _targets = targets;
        _audiences = audiences;
        _users = users;
        _files = files;
        S = stringLocalizer;
    }

    /// <summary>
    /// Writes posted values to a rule. Nothing is written when one of them can't be read.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <param name="input">The values.</param>
    /// <returns>What can't be read, by the name of the value; empty when the values were written.</returns>
    public async Task<IReadOnlyList<KeyValuePair<string, string>>> ApplyAsync(LearningRequirement rule, RequiredLearningInput input)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(input);

        var errors = new List<KeyValuePair<string, string>>();
        var userIds = new List<string>();

        foreach (var userName in (input.UserNames ?? string.Empty).Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            // A user who was deleted since is shown by the id the rule keeps, and stays until somebody takes it out.
            var userId = await _users.FindUserIdAsync(userName)
                ?? rule.UserIds.FirstOrDefault(id => string.Equals(id, userName, StringComparison.Ordinal));

            if (userId is null)
            {
                errors.Add(new(nameof(RequiredLearningInput.UserNames), S["No user is named '{0}'.", userName]));
            }
            else
            {
                userIds.Add(userId);
            }
        }

        var reminders = new List<int>();

        foreach (var value in (input.ReminderDays ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (int.TryParse(value, out var days) && days > 0)
            {
                reminders.Add(days);
            }
            else
            {
                errors.Add(new(nameof(RequiredLearningInput.ReminderDays), S["'{0}' is not a number of days.", value]));
            }
        }

        if (errors.Count > 0)
        {
            return errors;
        }

        rule.Name = input.Name;
        rule.Enabled = input.Enabled;
        rule.TargetKind = input.TargetKind;
        rule.TargetId = input.TargetId;
        rule.AudienceName = input.AudienceName;
        rule.UserIds = userIds;
        rule.DueRule = input.DueRule;
        rule.DueDate = input.DueRule == RequiredLearningDueRule.FixedDate ? input.DueDate : null;
        rule.DueDays = input.DueDays;
        rule.ReminderDays = reminders;
        rule.EscalateAfterDays = input.EscalateAfterDays;

        return errors;
    }

    /// <summary>
    /// Gets the values of a rule as its page shows them.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <returns>The values.</returns>
    public async Task<RequiredLearningInput> DescribeAsync(LearningRequirement rule)
    {
        ArgumentNullException.ThrowIfNull(rule);

        var userIds = rule.UserIds ?? [];
        var names = await _users.GetUserNamesAsync(userIds);

        return new RequiredLearningInput(
            rule.Name,
            rule.Enabled,
            rule.TargetKind,
            rule.TargetId,
            rule.AudienceName,
            string.Join(", ", userIds.Select(userId => names.TryGetValue(userId, out var name) ? name : userId)),
            rule.DueRule,
            rule.DueDate,
            rule.DueDays,
            string.Join(", ", rule.ReminderDays ?? []),
            rule.EscalateAfterDays);
    }

    /// <summary>
    /// Gets the name of what a rule requires.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The name, or the id when it is gone or its feature is turned off.</returns>
    public async Task<string> GetTargetNameAsync(LearningRequirement rule, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rule);

        var target = _targets.FirstOrDefault(candidate => candidate.Kind == rule.TargetKind);

        return target is null ? rule.TargetId : await target.GetDisplayTextAsync(rule.TargetId, cancellationToken) ?? rule.TargetId;
    }

    /// <summary>
    /// Lists what a rule can require, by kind.
    /// </summary>
    /// <param name="selectedKind">The kind the rule has.</param>
    /// <param name="selectedId">What the rule requires now.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The kinds with their choices.</returns>
    public async Task<IReadOnlyList<RequiredLearningTargetChoice>> ListTargetsAsync(string selectedKind, string selectedId, CancellationToken cancellationToken = default)
    {
        var choices = new List<RequiredLearningTargetChoice>();

        foreach (var target in _targets)
        {
            choices.Add(new RequiredLearningTargetChoice
            {
                Kind = target.Kind,
                DisplayName = target.DisplayName,
                Options = (await target.GetOptionsAsync(cancellationToken))
                    .Select(option => new SelectListItem(option.DisplayText, option.Id, target.Kind == selectedKind && option.Id == selectedId))
                    .ToList(),
            });
        }

        return choices;
    }

    /// <summary>
    /// Lists the audiences a rule can be about.
    /// </summary>
    /// <param name="selectedName">The audience the rule has.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The choices.</returns>
    public async Task<IList<SelectListItem>> ListAudiencesAsync(string selectedName, CancellationToken cancellationToken = default)
        => (await _audiences.ListAsync(cancellationToken))
            .Select(audience => new SelectListItem(audience.DisplayName, audience.Name, string.Equals(audience.Name, selectedName, StringComparison.OrdinalIgnoreCase)))
            .ToList();

    /// <summary>
    /// Deletes a rule, the states of its people and the evidence of their exemptions. The enrollments it made stay.
    /// </summary>
    /// <param name="requirementId">The rule.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="false"/> when there is no such rule.</returns>
    public async Task<bool> DeleteAsync(string requirementId, CancellationToken cancellationToken = default)
    {
        var evidence = new List<string>();

        for (var skip = 0; ; skip += EvidencePageSize)
        {
            var (_, page) = await _requiredLearning.PageAsync(requirementId, RequiredLearningState.Exempt, skip, EvidencePageSize, cancellationToken);

            evidence.AddRange(page.Select(assignment => assignment.Exemption?.EvidenceFileId).Where(fileId => !string.IsNullOrEmpty(fileId)));

            if (page.Count < EvidencePageSize)
            {
                break;
            }
        }

        if (!await _requiredLearning.DeleteAsync(requirementId, cancellationToken))
        {
            return false;
        }

        foreach (var fileId in evidence)
        {
            await _files.DeleteAsync(fileId, cancellationToken);
        }

        return true;
    }
}
