using System.ComponentModel.DataAnnotations;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Payroll.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// Stamps the new hire rules and checks them: one of a state on any day.
/// </summary>
public sealed class NewHireReportingRuleHandler : CatalogEntryHandlerBase<NewHireReportingRule>
{
    private readonly NewHireReportingRuleStore _store;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="NewHireReportingRuleHandler"/> class.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public NewHireReportingRuleHandler(NewHireReportingRuleStore store, IClock clock, IStringLocalizer<NewHireReportingRuleHandler> stringLocalizer)
    {
        _store = store;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override Task InitializingAsync(InitializingContext<NewHireReportingRule> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task InitializedAsync(InitializedContext<NewHireReportingRule> context, CancellationToken cancellationToken = default)
    {
        context.Model.CreatedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task UpdatingAsync(UpdatingContext<NewHireReportingRule> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);
        context.Model.ModifiedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override async Task ValidatingAsync(ValidatingContext<NewHireReportingRule> context, CancellationToken cancellationToken = default)
    {
        var rule = context.Model;

        rule.Jurisdiction = rule.Jurisdiction?.Trim().ToUpperInvariant();

        if (string.IsNullOrEmpty(rule.Jurisdiction))
        {
            context.Result.Fail(new ValidationResult(S["Enter the code of the country or state, such as US-CA."], [nameof(NewHireReportingRule.Jurisdiction)]));
        }

        if (rule.Days is null && rule.DaysAway is null)
        {
            context.Result.Fail(new ValidationResult(S["Enter the days to report a hire, or the days away."], [nameof(NewHireReportingRule.Days)]));
        }

        if (rule.Days is < 0 or > 366)
        {
            context.Result.Fail(new ValidationResult(S["The days are from 0 to 366."], [nameof(NewHireReportingRule.Days)]));
        }

        if (rule.DaysAway is < 0 or > 366)
        {
            context.Result.Fail(new ValidationResult(S["The days are from 0 to 366."], [nameof(NewHireReportingRule.DaysAway)]));
        }

        if (rule.LastDay < rule.FirstDay)
        {
            context.Result.Fail(new ValidationResult(S["The last day is before the first day."], [nameof(NewHireReportingRule.LastDay)]));
        }
        else if ((await _store.GetAllAsync(cancellationToken)).Any(other => other.ItemId != rule.ItemId
            && other.Jurisdiction == rule.Jurisdiction
            && (other.LastDay is null || rule.FirstDay is null || other.LastDay >= rule.FirstDay)
            && (rule.LastDay is null || other.FirstDay is null || rule.LastDay >= other.FirstDay)))
        {
            context.Result.Fail(new ValidationResult(S["Another rule of this state is in effect on some of these days. Give it a last day first."], [nameof(NewHireReportingRule.FirstDay)]));
        }
    }
}
