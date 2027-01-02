using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Learning.Programs.Models;
using CrestApps.OrchardCore.Learning.Programs.Services;
using CrestApps.OrchardCore.YesSql.Core.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using YesSql;

namespace CrestApps.OrchardCore.Learning.Programs.AI;

/// <summary>
/// Applies a required-training rule now, as 'Run now' on its page does, once what it does was shown.
/// </summary>
internal sealed class RunRequiredLearningTool : SignedInAITool
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "runRequiredLearning";

    private const int MaxNotEnrolled = 50;
    private const int PageSize = 200;

    private static readonly JsonElement _schema = Schema($$"""
        {
          "type": "object",
          "properties": {
            "rule": { "type": "string", "description": "{{RequiredLearningAIRecords.RuleDescription}}" },
            "previewToken": { "type": "string", "description": "The token previewRequiredLearning returned for this rule." }
          },
          "required": ["rule", "previewToken"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Applies a required-training rule now: enrolls the people it newly covers and tells them, and releases those who left the group. Call previewRequiredLearning first, show the user who is affected, and pass its previewToken. The site applies a new or changed rule within the hour and every enabled rule about once a day, so run one only when the user doesn't want to wait.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc/>
    protected override string Refused => "The rule was not run";

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        // The run reads and saves in a unit of work of its own: what this message changed is written first.
        if (services.GetService<ISession>() is { } session)
        {
            await session.SaveChangesAsync(cancellationToken);
        }

        LearningRequirement rule;

        await using (var scope = services.CreateAsyncScope())
        {
            (rule, var problem) = await RequiredLearningAIRecords.FindRuleAsync(scope.ServiceProvider, AIModuleTools.ReadString(arguments, "rule"), cancellationToken);

            if (rule is null)
            {
                return Refuse(problem);
            }

            var preview = await scope.ServiceProvider.GetRequiredService<IRequiredLearningService>().PreviewRunAsync(rule.ItemId, cancellationToken);

            if (preview.Problem is not null)
            {
                return Refuse(preview.Problem);
            }

            if (RequiredLearningPreviews.IsEmpty(preview))
            {
                return Refuse("it would change nothing. Everyone it covers has the training already.");
            }

            var refusal = await AIActionPreviews.TakeAsync(
                services,
                RequiredLearningPreviews.Purpose,
                AIModuleTools.ReadString(arguments, "previewToken"),
                RequiredLearningPreviews.Fingerprint(rule, preview),
                Refused,
                PreviewRequiredLearningTool.TheName,
                cancellationToken);

            if (refusal is not null)
            {
                return refusal;
            }
        }

        var (result, notEnrolled) = await UnitOfWork.RunAsync(services, async scoped =>
        {
            var ran = await scoped.GetRequiredService<IRequiredLearningService>().RunAsync(rule.ItemId, caller.Identity?.Name, cancellationToken);

            return (ran, ran.Problem is null ? await ListNotEnrolledAsync(scoped, rule.ItemId, cancellationToken) : []);
        });

        if (result.Problem is not null)
        {
            return Refuse(result.Problem);
        }

        return AIModuleTools.Json(new
        {
            message = string.Concat(
                $"The rule '{rule.Name}' was run. It covers {result.Covered} people: {result.Added} newly required, {result.Removed} no longer required.",
                notEnrolled.Count > 0 ? " Some people could not be enrolled: tell the user who and why." : null),
            ruleId = rule.ItemId,
            covered = result.Covered,
            newlyRequired = result.Added,
            noLongerRequired = result.Removed,
            notEnrolled = notEnrolled.Count > 0 ? notEnrolled : null,
        });
    }

    private static async Task<List<object>> ListNotEnrolledAsync(IServiceProvider services, string requirementId, CancellationToken cancellationToken)
    {
        var service = services.GetRequiredService<IRequiredLearningService>();
        var refused = new List<RequiredLearningAssignment>();

        for (var skip = 0; refused.Count < MaxNotEnrolled; skip += PageSize)
        {
            var (_, page) = await service.PageAsync(requirementId, state: null, skip, PageSize, cancellationToken);

            refused.AddRange(page.Where(assignment => assignment.IsOpen && assignment.StartError is not null));

            if (page.Count < PageSize)
            {
                break;
            }
        }

        var errors = services.GetRequiredService<RequiredLearningStartErrorText>();
        var people = await RequiredLearningAIRecords.GetPeopleAsync(services, refused.Select(assignment => assignment.UserId), cancellationToken);

        return [.. refused
            .Take(MaxNotEnrolled)
            .Select(assignment => new { person = RequiredLearningAIRecords.NameOf(people, assignment.UserId), reason = errors.Get(assignment.StartError) })];
    }
}
