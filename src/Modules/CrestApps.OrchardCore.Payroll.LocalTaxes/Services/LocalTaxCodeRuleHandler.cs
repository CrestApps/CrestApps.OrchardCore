using System.ComponentModel.DataAnnotations;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Payroll.LocalTaxes.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll.LocalTaxes.Services;

/// <summary>
/// Stamps how each state's local tax codes are found and checks it: one rule of a state on any day, and a list whose lines can be read.
/// </summary>
public sealed class LocalTaxCodeRuleHandler : CatalogEntryHandlerBase<LocalTaxCodeRule>
{
    private readonly LocalTaxCodeRuleStore _store;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="LocalTaxCodeRuleHandler"/> class.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public LocalTaxCodeRuleHandler(LocalTaxCodeRuleStore store, IClock clock, IStringLocalizer<LocalTaxCodeRuleHandler> stringLocalizer)
    {
        _store = store;
        _clock = clock;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override Task InitializingAsync(InitializingContext<LocalTaxCodeRule> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task InitializedAsync(InitializedContext<LocalTaxCodeRule> context, CancellationToken cancellationToken = default)
    {
        context.Model.CreatedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task UpdatingAsync(UpdatingContext<LocalTaxCodeRule> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);
        context.Model.ModifiedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override async Task ValidatingAsync(ValidatingContext<LocalTaxCodeRule> context, CancellationToken cancellationToken = default)
    {
        var rule = context.Model;

        rule.Jurisdiction = rule.Jurisdiction?.Trim().ToUpperInvariant();

        if (string.IsNullOrEmpty(rule.Jurisdiction))
        {
            context.Result.Fail(new ValidationResult(S["Enter the code of the state, such as US-OH."], [nameof(LocalTaxCodeRule.Jurisdiction)]));
        }

        if ((rule.Places ?? []).FirstOrDefault(line => LocalTaxPlace.Parse(line) is null) is { } wrong)
        {
            context.Result.Fail(new ValidationResult(S["Write each place as code|county|municipality|school district. This line isn't: {0}", wrong], [nameof(LocalTaxCodeRule.Places)]));
        }
        else if (rule.Places is not { Count: > 0 } && new[] { rule.Home, rule.Work, rule.Nonresident }.Any(source => source is LocalTaxCodeSource.CountyList or LocalTaxCodeSource.SchoolDistrictList or LocalTaxCodeSource.SubdivisionList))
        {
            context.Result.Fail(new ValidationResult(S["Enter the places of the state's list."], [nameof(LocalTaxCodeRule.Places)]));
        }

        if ((rule.CityOfCounty ?? new Dictionary<string, string>()).Any(pair => string.IsNullOrWhiteSpace(pair.Value)))
        {
            context.Result.Fail(new ValidationResult(S["Write each county once on its own line, with its FIPS code, a space and the city's code."], [nameof(LocalTaxCodeRule.CityOfCounty)]));
        }

        if (rule.LastDay < rule.FirstDay)
        {
            context.Result.Fail(new ValidationResult(S["The last day is before the first day."], [nameof(LocalTaxCodeRule.LastDay)]));
        }
        else if ((await _store.GetAllAsync(cancellationToken)).Any(other => other.ItemId != rule.ItemId
            && string.Equals(other.Jurisdiction, rule.Jurisdiction, StringComparison.OrdinalIgnoreCase)
            && (other.LastDay is null || rule.FirstDay is null || other.LastDay >= rule.FirstDay)
            && (rule.LastDay is null || other.FirstDay is null || rule.LastDay >= other.FirstDay)))
        {
            context.Result.Fail(new ValidationResult(S["Another rule of this state is in effect on some of these days. Give it a last day first."], [nameof(LocalTaxCodeRule.FirstDay)]));
        }
    }
}
