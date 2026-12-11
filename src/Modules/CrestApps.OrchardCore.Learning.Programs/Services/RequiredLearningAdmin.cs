using CrestApps.OrchardCore.FileStorage;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Programs.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Learning.Programs.Services;

/// <summary>
/// The values the Required learning editor posts for a rule: people by user name, reminder days as text.
/// </summary>
/// <param name="Name">The rule's name.</param>
/// <param name="Enabled">Whether the rule runs.</param>
/// <param name="TargetKind">What is required: Course, LearningPath or CertificationPath.</param>
/// <param name="TargetId">The id of the course or path.</param>
/// <param name="AudienceName">The user audience, or <see langword="null"/>.</param>
/// <param name="UserNames">The named people, by user name, separated by commas, semicolons or lines.</param>
/// <param name="DueRule">How the due date is set.</param>
/// <param name="DueDate">The fixed due date.</param>
/// <param name="DueDays">The days after being required or hired.</param>
/// <param name="ReminderDays">The days before the due date reminders go, separated by commas.</param>
/// <param name="EscalateAfterDays">The days after the due date the manager is told, or <see langword="null"/>.</param>
public sealed record RequiredLearningInput(
    string Name,
    bool Enabled,
    string TargetKind,
    string TargetId,
    string AudienceName,
    string UserNames,
    RequiredLearningDueRule DueRule,
    DateOnly? DueDate,
    int DueDays,
    string ReminderDays,
    int? EscalateAfterDays);

/// <summary>
/// The outcome of an exemption.
/// </summary>
/// <param name="Assignment">The exempt assignment, or <see langword="null"/> when it was refused.</param>
/// <param name="Error">Why it was refused: <see cref="RequiredLearningAdmin.ReasonRequired"/>,
/// <see cref="RequiredLearningAdmin.NotFound"/> or <see cref="RequiredLearningAdmin.Refused"/>.</param>
public sealed record RequiredLearningExemptResult(RequiredLearningAssignment Assignment, string Error)
{
    /// <summary>
    /// Gets whether the person is exempt.
    /// </summary>
    public bool Succeeded => Error is null;
}

/// <summary>
/// Who a rule would cover, as its Preview page shows them.
/// </summary>
/// <param name="Count">How many people the rule covers.</param>
/// <param name="People">The first people, by name, with whether the rule already requires it of them.</param>
public sealed record RequiredLearningPreview(int Count, IReadOnlyList<RequiredLearningPreviewPerson> People);

/// <summary>
/// One person of a preview.
/// </summary>
/// <param name="UserId">The user id.</param>
/// <param name="UserName">The user name.</param>
/// <param name="AlreadyRequired">Whether the rule already requires it of the person.</param>
public sealed record RequiredLearningPreviewPerson(string UserId, string UserName, bool AlreadyRequired);

/// <summary>
/// What the Required learning pages do with rules and exemptions, for the pages and the AI tools alike: applying the
/// editor's values to a rule, deleting a rule with the evidence of its exemptions, exempting a person with or without
/// an evidence file, taking an exemption back with its evidence, and previewing who a rule covers.
/// </summary>
public sealed class RequiredLearningAdmin
{
    /// <summary>
    /// The exemption was refused because it has no reason.
    /// </summary>
    public const string ReasonRequired = "ReasonRequired";

    /// <summary>
    /// The assignment does not exist.
    /// </summary>
    public const string NotFound = "NotFound";

    /// <summary>
    /// The person can't be exempted: completed or no longer required.
    /// </summary>
    public const string Refused = "Refused";

    private const int EvidencePageSize = 500;

    private readonly IRequiredLearningService _requiredLearning;
    private readonly IEnumerable<IRequiredLearningTarget> _targets;
    private readonly LearnerUserLookup _users;
    private readonly IProtectedFileStore<RequiredLearningEvidence> _files;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="RequiredLearningAdmin"/> class.
    /// </summary>
    public RequiredLearningAdmin(
        IRequiredLearningService requiredLearning,
        IEnumerable<IRequiredLearningTarget> targets,
        LearnerUserLookup users,
        IProtectedFileStore<RequiredLearningEvidence> files,
        IStringLocalizer<RequiredLearningAdmin> stringLocalizer)
    {
        _requiredLearning = requiredLearning;
        _targets = targets;
        _users = users;
        _files = files;
        S = stringLocalizer;
    }

    /// <summary>
    /// Applies the editor's values to a rule: the people by user name and the reminder days. Nothing is applied when a
    /// value can't be read; the rule is not saved.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <param name="input">The values.</param>
    /// <returns>The errors by field name; empty when the values were applied.</returns>
    public async Task<IReadOnlyList<KeyValuePair<string, string>>> ApplyAsync(LearningRequirement rule, RequiredLearningInput input)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(input);

        var errors = new List<KeyValuePair<string, string>>();
        var userIds = new List<string>();

        foreach (var userName in (input.UserNames ?? string.Empty).Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var userId = await _users.FindUserIdAsync(userName);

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
    /// Describes a rule as the editor shows it: the people as user names and the reminder days as text.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <returns>The values.</returns>
    public async Task<RequiredLearningInput> DescribeAsync(LearningRequirement rule)
    {
        ArgumentNullException.ThrowIfNull(rule);

        var names = await _users.GetUserNamesAsync(rule.UserIds ?? []);

        return new RequiredLearningInput(
            rule.Name,
            rule.Enabled,
            rule.TargetKind,
            rule.TargetId,
            rule.AudienceName,
            string.Join(", ", (rule.UserIds ?? []).Select(userId => names.TryGetValue(userId, out var name) ? name : userId)),
            rule.DueRule,
            rule.DueDate,
            rule.DueDays,
            string.Join(", ", rule.ReminderDays ?? []),
            rule.EscalateAfterDays);
    }

    /// <summary>
    /// Deletes a rule with the evidence files of its exemptions. The enrollments it made stay.
    /// </summary>
    /// <param name="requirementId">The rule.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns><see langword="false"/> when there was no such rule.</returns>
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

    /// <summary>
    /// Exempts a person from a rule with a reason and, optionally, an evidence file. A new file replaces the evidence of
    /// the exemption it replaces; a file of a refused exemption is not kept.
    /// </summary>
    /// <param name="assignmentId">The person's assignment.</param>
    /// <param name="reason">Why the person is exempt.</param>
    /// <param name="grantedBy">Who exempts them.</param>
    /// <param name="evidenceFileName">The evidence file's name, or <see langword="null"/>.</param>
    /// <param name="evidence">The evidence file, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The outcome.</returns>
    public async Task<RequiredLearningExemptResult> ExemptAsync(string assignmentId, string reason, string grantedBy, string evidenceFileName = null, Stream evidence = null, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return new RequiredLearningExemptResult(null, ReasonRequired);
        }

        var assignment = await _requiredLearning.FindAssignmentAsync(assignmentId, cancellationToken);

        if (assignment is null)
        {
            return new RequiredLearningExemptResult(null, NotFound);
        }

        var exemption = new RequiredLearningExemption { Reason = reason.Trim(), GrantedBy = grantedBy };
        var previousEvidence = assignment.Exemption?.EvidenceFileId;

        if (evidence is not null)
        {
            var saved = await _files.SaveAsync(evidenceFileName, evidence, cancellationToken);

            exemption.EvidenceFileId = saved.FileId;
            exemption.EvidenceFileName = saved.FileName;
        }

        var exempt = await _requiredLearning.ExemptAsync(assignmentId, exemption, cancellationToken);

        if (exempt is null)
        {
            // The exemption was refused: the file uploaded for it belongs to nothing.
            if (exemption.EvidenceFileId is { } orphan)
            {
                await _files.DeleteAsync(orphan, cancellationToken);
            }

            return new RequiredLearningExemptResult(null, Refused);
        }

        // A new file replaces the evidence of the exemption it replaces.
        if (exemption.EvidenceFileId is not null && previousEvidence is not null && previousEvidence != exemption.EvidenceFileId)
        {
            await _files.DeleteAsync(previousEvidence, cancellationToken);
        }

        return new RequiredLearningExemptResult(exempt, null);
    }

    /// <summary>
    /// Takes an exemption back, so the person is required again; its evidence file is not kept.
    /// </summary>
    /// <param name="assignmentId">The person's assignment.</param>
    /// <param name="actor">Who takes it back.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The assignment, or <see langword="null"/> when there was no such exemption.</returns>
    public async Task<RequiredLearningAssignment> RemoveExemptionAsync(string assignmentId, string actor, CancellationToken cancellationToken = default)
    {
        var evidence = (await _requiredLearning.FindAssignmentAsync(assignmentId, cancellationToken))?.Exemption?.EvidenceFileId;
        var assignment = await _requiredLearning.RemoveExemptionAsync(assignmentId, actor, cancellationToken);

        if (assignment is null)
        {
            return null;
        }

        // The evidence of an exemption taken back is not kept.
        if (evidence is not null)
        {
            await _files.DeleteAsync(evidence, cancellationToken);
        }

        return assignment;
    }

    /// <summary>
    /// Lists who a rule would cover and who already has it, sorted by name.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <param name="take">The most people to list.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The preview.</returns>
    public async Task<RequiredLearningPreview> PreviewAsync(LearningRequirement rule, int take, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rule);

        var userIds = await _requiredLearning.PreviewAsync(rule, cancellationToken);
        var shown = userIds.Take(Math.Max(0, take)).ToArray();
        var names = await _users.GetUserNamesAsync(shown);
        var already = (await _requiredLearning.ListForUsersAsync(shown, cancellationToken))
            .Where(assignment => assignment.RequirementId == rule.ItemId && assignment.State != RequiredLearningState.NotRequired)
            .Select(assignment => assignment.UserId)
            .ToHashSet(StringComparer.Ordinal);

        return new RequiredLearningPreview(
            userIds.Count,
            shown
                .Select(userId => new RequiredLearningPreviewPerson(userId, names.TryGetValue(userId, out var name) ? name : userId, already.Contains(userId)))
                .OrderBy(person => person.UserName, StringComparer.CurrentCultureIgnoreCase)
                .ToArray());
    }

    /// <summary>
    /// Gets the name of what a rule requires (the course's or path's title), or the rule's name.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The name.</returns>
    public async Task<string> GetTargetNameAsync(LearningRequirement rule, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rule);

        var target = _targets.FirstOrDefault(candidate => candidate.Kind == rule.TargetKind);

        return target is null ? rule.TargetId : await target.GetDisplayTextAsync(rule.TargetId, cancellationToken) ?? rule.TargetId;
    }
}
