using System.ComponentModel.DataAnnotations;
using System.Globalization;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.AI.Records;
using CrestApps.OrchardCore.Learning.Programs.Models;
using CrestApps.OrchardCore.Learning.Programs.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Learning.Programs.AI;

/// <summary>
/// The <c>learningRequirement</c> record kind: how the record tools find, list, check, save and delete required learning
/// rules, through the services the 'Required learning' page uses.
/// </summary>
internal static class LearningRequirementRecordKind
{
    /// <summary>
    /// The name of the kind.
    /// </summary>
    public const string Name = "learningRequirement";

    /// <summary>
    /// Finds a rule.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="id">The rule's id.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The rule, or <see langword="null"/>.</returns>
    public static async ValueTask<LearningRequirement> FindAsync(IServiceProvider services, string id, CancellationToken cancellationToken)
        => await services.GetRequiredService<IRequiredLearningService>().FindByIdAsync(id, cancellationToken);

    /// <summary>
    /// Lists a page of rules by name.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="query">The words in the name and the page.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The page.</returns>
    public static async ValueTask<PageResult<LearningRequirement>> ListAsync(IServiceProvider services, AIRecordQuery query, CancellationToken cancellationToken)
    {
        var text = query.Text?.Trim();
        var rules = (await services.GetRequiredService<IRequiredLearningService>().ListAsync(cancellationToken))
            .Where(rule => string.IsNullOrEmpty(text) || rule.Name?.Contains(text, StringComparison.OrdinalIgnoreCase) == true)
            .OrderBy(rule => rule.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
        var pageSize = Math.Max(1, query.PageSize);

        return new PageResult<LearningRequirement>
        {
            Count = rules.Length,
            Entries = [.. rules.Skip((Math.Max(1, query.Page) - 1) * pageSize).Take(pageSize)],
        };
    }

    /// <summary>
    /// Makes a new rule with the values the page starts with.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The rule, not saved.</returns>
    public static ValueTask<LearningRequirement> NewAsync(IServiceProvider services, CancellationToken cancellationToken)
        => ValueTask.FromResult(new LearningRequirement
        {
            TargetKind = ProgramsConstants.TargetKinds.Course,
            DueDays = 30,
            ReminderDays = [7, 1],
        });

    /// <summary>
    /// Checks a rule as its page does.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="rule">The rule, with the posted values bound.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The outcome.</returns>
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
    /// Saves a rule.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="rule">The rule.</param>
    /// <param name="isNew">Whether it is new.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>A task that represents the work.</returns>
    public static async ValueTask SaveAsync(IServiceProvider services, LearningRequirement rule, bool isNew, CancellationToken cancellationToken)
    {
        var errors = await services.GetRequiredService<IRequiredLearningService>().SaveAsync(rule, cancellationToken);

        if (errors.Count > 0)
        {
            throw new InvalidOperationException(string.Join(" ", errors));
        }
    }

    /// <summary>
    /// Deletes a rule with the evidence of its exemptions, as the page does.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="rule">The rule.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns><see langword="false"/> when nothing was deleted.</returns>
    public static async ValueTask<bool> DeleteAsync(IServiceProvider services, LearningRequirement rule, CancellationToken cancellationToken)
        => await services.GetRequiredService<RequiredLearningRules>().DeleteAsync(rule.ItemId, cancellationToken);

    /// <summary>
    /// Gets what the tools return of a rule.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <returns>The values.</returns>
    public static object Project(LearningRequirement rule)
        => new
        {
            id = rule.ItemId,
            name = rule.Name,
            enabled = rule.Enabled,
            targetKind = rule.TargetKind,
            targetId = rule.TargetId,
            audienceName = rule.AudienceName,
            namedPeople = rule.UserIds?.Count ?? 0,
            dueRule = rule.DueRule.ToString(),
            dueDate = rule.DueDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            dueDays = rule.DueRule is RequiredLearningDueRule.DaysAfterRequired or RequiredLearningDueRule.DaysAfterHire ? rule.DueDays : (int?)null,
            reminderDays = rule.ReminderDays ?? [],
            escalateAfterDays = rule.EscalateAfterDays,
            coveredAtLastRun = rule.LastRunUtc is null ? (int?)null : rule.LastRunCovered,
        };
}
