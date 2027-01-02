using System.ComponentModel.DataAnnotations;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Payroll.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// Stamps the rules of the states and checks them: one for a box, a tax and a state on any day.
/// </summary>
public sealed class PayCodeStateRuleHandler : CatalogEntryHandlerBase<PayCodeStateRule>
{
    private readonly PayCodeStateRuleStore _store;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="PayCodeStateRuleHandler"/> class.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public PayCodeStateRuleHandler(PayCodeStateRuleStore store, IClock clock, IStringLocalizer<PayCodeStateRuleHandler> stringLocalizer)
    {
        _store = store;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override Task InitializingAsync(InitializingContext<PayCodeStateRule> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task InitializedAsync(InitializedContext<PayCodeStateRule> context, CancellationToken cancellationToken = default)
    {
        context.Model.CreatedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task UpdatingAsync(UpdatingContext<PayCodeStateRule> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);
        context.Model.ModifiedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override async Task ValidatingAsync(ValidatingContext<PayCodeStateRule> context, CancellationToken cancellationToken = default)
    {
        var rule = context.Model;

        rule.Jurisdiction = rule.Jurisdiction?.Trim().ToUpperInvariant();
        rule.FormBoxes = [.. (rule.FormBoxes ?? []).Where(box => !string.IsNullOrWhiteSpace(box)).Select(box => box.Trim()).Distinct(StringComparer.Ordinal)];

        if (string.IsNullOrEmpty(rule.Jurisdiction) || !rule.Jurisdiction.Contains('-', StringComparison.Ordinal))
        {
            context.Result.Fail(new ValidationResult(S["Enter the state's code, such as US-PA."], [nameof(PayCodeStateRule.Jurisdiction)]));
        }

        if (string.IsNullOrWhiteSpace(rule.Category))
        {
            context.Result.Fail(new ValidationResult(S["Choose the tax."], [nameof(PayCodeStateRule.Category)]));
        }

        if (rule.FormBoxes.Count == 0)
        {
            context.Result.Fail(new ValidationResult(S["Enter the form boxes of the pay, such as W2:12D."], [nameof(PayCodeStateRule.FormBoxes)]));
        }

        if (rule.LastDay < rule.FirstDay)
        {
            context.Result.Fail(new ValidationResult(S["The last day is before the first day."], [nameof(PayCodeStateRule.LastDay)]));
        }
        else if ((await _store.GetAllAsync(cancellationToken)).Any(other => other.ItemId != rule.ItemId
            && other.Jurisdiction == rule.Jurisdiction
            && other.Category == rule.Category
            && (other.FormBoxes ?? []).Intersect(rule.FormBoxes, StringComparer.Ordinal).Any()
            && (other.LastDay is null || rule.FirstDay is null || other.LastDay >= rule.FirstDay)
            && (rule.LastDay is null || other.FirstDay is null || rule.LastDay >= other.FirstDay)))
        {
            context.Result.Fail(new ValidationResult(S["Another rule of this state has one of these form boxes for the tax on some of these days. Give it a last day first."], [nameof(PayCodeStateRule.FormBoxes)]));
        }
    }
}
