using System.ComponentModel.DataAnnotations;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.AI.Records;
using CrestApps.OrchardCore.Learning.Programs.Models;
using CrestApps.OrchardCore.Learning.Programs.Services;
using CrestApps.OrchardCore.Learning.Programs.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Learning.Programs.AITools;

/// <summary>
/// The <c>learningRequirement</c> record kind: the required-learning rules, read and written by the generic record tools
/// through the rule editor's fields and the Required learning pages' services (people by user name, reminder days as
/// text, the service's checks, and a delete that takes the evidence of the rule's exemptions with it).
/// </summary>
internal static class LearningRequirementRecordKind
{
    /// <summary>
    /// The name of the kind.
    /// </summary>
    public const string Name = "learningRequirement";

    /// <summary>
    /// Finds a rule by its id.
    /// </summary>
    public static async ValueTask<LearningRequirement> FindAsync(IServiceProvider services, string id, CancellationToken cancellationToken)
        => await services.GetRequiredService<IRequiredLearningService>().FindByIdAsync(id, cancellationToken);

    /// <summary>
    /// Lists a page of rules by name.
    /// </summary>
    public static async ValueTask<PageResult<LearningRequirement>> ListAsync(IServiceProvider services, AIRecordQuery query, CancellationToken cancellationToken)
    {
        var text = query.Text?.Trim();
        var rules = (await services.GetRequiredService<IRequiredLearningService>().ListAsync(cancellationToken))
            .Where(rule => string.IsNullOrEmpty(text) || (rule.Name ?? string.Empty).Contains(text, StringComparison.OrdinalIgnoreCase))
            .OrderBy(rule => rule.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Max(1, query.PageSize);

        return new PageResult<LearningRequirement>
        {
            Count = rules.Count,
            Entries = rules.Skip((page - 1) * pageSize).Take(pageSize).ToList(),
        };
    }

    /// <summary>
    /// Makes a new rule: a course for everyone of an audience, enabled, with no due date.
    /// </summary>
    public static ValueTask<LearningRequirement> NewAsync(IServiceProvider services, CancellationToken cancellationToken)
        => ValueTask.FromResult(new LearningRequirement { TargetKind = ProgramsConstants.TargetKinds.Course, Enabled = true });

    /// <summary>
    /// Checks a rule as the Required learning service does before it saves.
    /// </summary>
    public static async ValueTask<ValidationResultDetails> ValidateAsync(IServiceProvider services, LearningRequirement rule, CancellationToken cancellationToken)
    {
        var result = new ValidationResultDetails();

        foreach (var error in await services.GetRequiredService<IRequiredLearningService>().ValidateAsync(rule, cancellationToken))
        {
            result.Fail(new ValidationResult(error));
        }

        return result;
    }

    /// <summary>
    /// Saves a rule through the Required learning service. Saving does not run it.
    /// </summary>
    public static async ValueTask SaveAsync(IServiceProvider services, LearningRequirement rule, bool isNew, CancellationToken cancellationToken)
    {
        var errors = await services.GetRequiredService<IRequiredLearningService>().SaveAsync(rule, cancellationToken);

        if (errors.Count > 0)
        {
            throw new InvalidOperationException(string.Join(" ", errors));
        }
    }

    /// <summary>
    /// Deletes a rule as its page does: with the evidence files of its exemptions; the enrollments it made stay.
    /// </summary>
    public static async ValueTask<bool> DeleteAsync(IServiceProvider services, LearningRequirement rule, CancellationToken cancellationToken)
        => await services.GetRequiredService<RequiredLearningAdmin>().DeleteAsync(rule.ItemId, cancellationToken);

    /// <summary>
    /// The allow-listed fields of a rule.
    /// </summary>
    public static object Project(LearningRequirement rule)
        => new
        {
            id = rule.ItemId,
            name = rule.Name,
            enabled = rule.Enabled,
            targetKind = rule.TargetKind,
            targetId = rule.TargetId,
            audienceName = rule.AudienceName,
            userIds = rule.UserIds ?? [],
            dueRule = rule.DueRule.ToString(),
            dueDate = rule.DueDate?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            dueDays = rule.DueDays,
            reminderDays = rule.ReminderDays ?? [],
            escalateAfterDays = rule.EscalateAfterDays,
            lastRunCovered = rule.LastRunCovered,
        };
}

/// <summary>
/// The rule editor's fields for the generic record tools: the values the Required learning editor posts, applied through
/// <see cref="RequiredLearningAdmin.ApplyAsync"/> as the page applies them.
/// </summary>
internal sealed class LearningRequirementRecordDisplayDriver : DisplayDriver<LearningRequirement>
{
    private readonly RequiredLearningAdmin _admin;
    private readonly IEnumerable<IRequiredLearningTarget> _targets;
    private readonly IServiceProvider _services;

    internal readonly IStringLocalizer S;

    public LearningRequirementRecordDisplayDriver(
        RequiredLearningAdmin admin,
        IEnumerable<IRequiredLearningTarget> targets,
        IServiceProvider services,
        IStringLocalizer<LearningRequirementRecordDisplayDriver> stringLocalizer)
    {
        _admin = admin;
        _targets = targets;
        _services = services;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override IDisplayResult Edit(LearningRequirement rule, BuildEditorContext context)
        => Initialize<LearningRequirementFieldsViewModel>("LearningRequirementFields_Edit", async model =>
        {
            var values = await _admin.DescribeAsync(rule);

            model.Name = values.Name;
            model.Enabled = values.Enabled;
            model.TargetKind = values.TargetKind;
            model.TargetId = values.TargetId;
            model.AudienceName = values.AudienceName;
            model.UserNames = values.UserNames;
            model.DueRule = values.DueRule;
            model.DueDate = values.DueDate?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            model.DueDays = values.DueDays;
            model.ReminderDays = values.ReminderDays;
            model.EscalateAfterDays = values.EscalateAfterDays;
            model.TargetKindOptions = _targets.Select(target => new SelectListItem(target.DisplayName, target.Kind, target.Kind == values.TargetKind)).ToList();

            if (_services.GetService<CrestApps.OrchardCore.Users.IUserAudienceService>() is { } audiences)
            {
                model.AudienceNameOptions = (await audiences.ListAsync())
                    .Select(audience => new SelectListItem(audience.DisplayName, audience.Name, string.Equals(audience.Name, values.AudienceName, StringComparison.OrdinalIgnoreCase)))
                    .ToList();
            }
        }).Location("Content:1");

    /// <inheritdoc />
    public override async Task<IDisplayResult> UpdateAsync(LearningRequirement rule, UpdateEditorContext context)
    {
        var posted = new LearningRequirementFieldsViewModel();

        await context.Updater.TryUpdateModelAsync(posted, Prefix);

        DateOnly? dueDate = null;

        if (!string.IsNullOrWhiteSpace(posted.DueDate))
        {
            if (DateOnly.TryParse(posted.DueDate, System.Globalization.CultureInfo.InvariantCulture, out var parsed))
            {
                dueDate = parsed;
            }
            else
            {
                context.Updater.ModelState.AddModelError(Key(nameof(posted.DueDate)), S["Write the due date as yyyy-MM-dd."]);
            }
        }

        var errors = await _admin.ApplyAsync(rule, new RequiredLearningInput(
            posted.Name,
            posted.Enabled,
            posted.TargetKind,
            posted.TargetId,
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

    private string Key(string name)
        => string.IsNullOrEmpty(Prefix) ? name : $"{Prefix}.{name}";
}
