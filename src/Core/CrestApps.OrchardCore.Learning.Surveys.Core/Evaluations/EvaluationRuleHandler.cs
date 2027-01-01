using System.ComponentModel.DataAnnotations;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Learning.Surveys.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Surveys.Core.Evaluations;

/// <summary>
/// Stamps evaluation rules, binds the values a recipe gives, and checks what a rule needs to work, so the editor, a recipe
/// and a deployment plan keep the same rules.
/// </summary>
public sealed class EvaluationRuleHandler : CatalogEntryHandlerBase<EvaluationRule>
{
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="EvaluationRuleHandler"/> class.
    /// </summary>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public EvaluationRuleHandler(IClock clock, IStringLocalizer<EvaluationRuleHandler> stringLocalizer)
    {
        _clock = clock;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override Task InitializingAsync(InitializingContext<EvaluationRule> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);

        if (context.Model.CreatedUtc == default)
        {
            context.Model.CreatedUtc = _clock.UtcNow;
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task UpdatingAsync(UpdatingContext<EvaluationRule> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);
        context.Model.ModifiedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task ValidatingAsync(ValidatingContext<EvaluationRule> context, CancellationToken cancellationToken = default)
    {
        var rule = context.Model;

        if (string.IsNullOrWhiteSpace(rule.DisplayText))
        {
            context.Result.Fail(new ValidationResult(S["A name is required."], [nameof(EvaluationRule.DisplayText)]));
        }

        if (string.IsNullOrWhiteSpace(rule.SurveyId))
        {
            context.Result.Fail(new ValidationResult(S["Choose the survey to send."], [nameof(EvaluationRule.SurveyId)]));
        }

        if (rule.DaysAfterCompletion is < 0 or > EvaluationRule.MaximumDays)
        {
            context.Result.Fail(new ValidationResult(S["The days after the completion must be from 0 to {0}.", EvaluationRule.MaximumDays], [nameof(EvaluationRule.DaysAfterCompletion)]));
        }

        if (rule.MinimumDaysBetween is < 0 or > EvaluationRule.MaximumDays)
        {
            context.Result.Fail(new ValidationResult(S["The days between two invitations must be from 0 to {0}.", EvaluationRule.MaximumDays], [nameof(EvaluationRule.MinimumDaysBetween)]));
        }

        if (!Enum.IsDefined(rule.Who))
        {
            context.Result.Fail(new ValidationResult(S["Choose who answers."], [nameof(EvaluationRule.Who)]));
        }

        return Task.CompletedTask;
    }
}
