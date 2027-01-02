using System.Globalization;
using CrestApps.OrchardCore.Learning.Programs.Models;
using CrestApps.OrchardCore.Learning.Programs.Services;
using CrestApps.OrchardCore.Learning.Programs.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Learning.Programs.AI;

/// <summary>
/// The fields of a required learning rule for the record tools. The rule's page has an editor of its own, for its view
/// model; both read and write the values through <see cref="RequiredLearningRules"/>.
/// </summary>
internal sealed class LearningRequirementRecordDisplayDriver : DisplayDriver<LearningRequirement>
{
    private const string DateFormat = "yyyy-MM-dd";

    private readonly RequiredLearningRules _rules;
    private readonly IEnumerable<IRequiredLearningTarget> _targets;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="LearningRequirementRecordDisplayDriver"/> class.
    /// </summary>
    /// <param name="rules">Reads and changes rules.</param>
    /// <param name="targets">The kinds of learning a rule can require.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public LearningRequirementRecordDisplayDriver(
        RequiredLearningRules rules,
        IEnumerable<IRequiredLearningTarget> targets,
        IStringLocalizer<LearningRequirementRecordDisplayDriver> stringLocalizer)
    {
        _rules = rules;
        _targets = targets;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override IDisplayResult Edit(LearningRequirement rule, BuildEditorContext context)
        => Initialize<LearningRequirementFieldsViewModel>("LearningRequirementFields_Edit", async model =>
        {
            var values = await _rules.DescribeAsync(rule);

            model.Name = values.Name;
            model.Enabled = values.Enabled;
            model.TargetKind = values.TargetKind;
            model.TargetId = values.TargetId;
            model.AudienceName = values.AudienceName;
            model.UserNames = values.UserNames;
            model.DueRule = values.DueRule;
            model.DueDate = values.DueDate?.ToString(DateFormat, CultureInfo.InvariantCulture);
            model.DueDays = values.DueDays;
            model.ReminderDays = values.ReminderDays;
            model.EscalateAfterDays = values.EscalateAfterDays;
            model.TargetKindOptions = [.. _targets.Select(target => new SelectListItem(target.DisplayName, target.Kind, target.Kind == values.TargetKind))];
            model.AudienceNameOptions = await _rules.ListAudiencesAsync(values.AudienceName);
        }).Location("Content:1");

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(LearningRequirement rule, UpdateEditorContext context)
    {
        var posted = new LearningRequirementFieldsViewModel();

        await context.Updater.TryUpdateModelAsync(posted, Prefix);

        DateOnly? dueDate = null;

        if (!string.IsNullOrWhiteSpace(posted.DueDate))
        {
            if (DateOnly.TryParseExact(posted.DueDate.Trim(), DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
            {
                dueDate = parsed;
            }
            else
            {
                context.Updater.ModelState.AddModelError(Key(nameof(posted.DueDate)), S["Write the due date as yyyy-MM-dd."]);
            }
        }

        var (targetId, problem) = await FindTargetAsync(posted.TargetKind, posted.TargetId);

        if (problem is not null)
        {
            context.Updater.ModelState.AddModelError(Key(nameof(posted.TargetId)), problem);
        }

        var errors = await _rules.ApplyAsync(rule, new RequiredLearningInput(
            posted.Name,
            posted.Enabled,
            posted.TargetKind,
            targetId,
            posted.AudienceName,
            posted.UserNames,
            posted.DueRule,
            dueDate,
            posted.DueDays,
            posted.ReminderDays,
            posted.EscalateAfterDays));

        foreach (var error in errors)
        {
            context.Updater.ModelState.AddModelError(Key(error.Key), error.Value);
        }

        return Edit(rule, context);
    }

    // People name a course by its title. An id is kept as it is, and the service says when it is not there.
    private async Task<(string TargetId, string Problem)> FindTargetAsync(string kind, string reference)
    {
        reference = reference?.Trim();

        if (string.IsNullOrEmpty(reference) || _targets.FirstOrDefault(target => target.Kind == kind) is not { } target)
        {
            return (reference, null);
        }

        var options = await target.GetOptionsAsync();

        if (options.Any(option => option.Id == reference))
        {
            return (reference, null);
        }

        var named = options.Where(option => string.Equals(option.DisplayText?.Trim(), reference, StringComparison.OrdinalIgnoreCase)).ToArray();

        return named.Length switch
        {
            0 => (reference, null),
            1 => (named[0].Id, null),
            _ => (reference, S["More than one {0} is called '{1}'. Give the id of one: {2}.", target.DisplayName, reference, string.Join(", ", named.Select(option => option.Id))]),
        };
    }

    private string Key(string name)
        => string.IsNullOrEmpty(Prefix) ? name : $"{Prefix}.{name}";
}
