using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Taxation.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Taxation.Core.Services;

/// <summary>
/// Stamps the taxes a site is expected to have rules for and checks them: a code that isn't in the list yet, a
/// jurisdiction, a category, and days in order.
/// </summary>
public sealed partial class IncomeTaxCoverageHandler : CatalogEntryHandlerBase<IncomeTaxCoverage>
{
    private readonly IClock _clock;
    private readonly IncomeTaxCoverageStore _store;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="IncomeTaxCoverageHandler"/> class.
    /// </summary>
    /// <param name="clock">The clock.</param>
    /// <param name="store">The store.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public IncomeTaxCoverageHandler(IClock clock, IncomeTaxCoverageStore store, IStringLocalizer<IncomeTaxCoverageHandler> stringLocalizer)
    {
        _clock = clock;
        _store = store;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override Task InitializingAsync(InitializingContext<IncomeTaxCoverage> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);
        Normalize(context.Model);

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task InitializedAsync(InitializedContext<IncomeTaxCoverage> context, CancellationToken cancellationToken = default)
    {
        context.Model.CreatedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override Task UpdatingAsync(UpdatingContext<IncomeTaxCoverage> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);
        Normalize(context.Model);
        context.Model.ModifiedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override async Task ValidatingAsync(ValidatingContext<IncomeTaxCoverage> context, CancellationToken cancellationToken = default)
    {
        var tax = context.Model;

        Normalize(tax);

        if (string.IsNullOrEmpty(tax.TaxCode))
        {
            context.Result.Fail(new ValidationResult(S["The tax code is required."], [nameof(IncomeTaxCoverage.TaxCode)]));
        }
        else if (await _store.FindByTaxCodeAsync(tax.TaxCode, cancellationToken) is { } other && other.ItemId != tax.ItemId)
        {
            context.Result.Fail(new ValidationResult(S["The tax {0} is already in the list.", tax.TaxCode], [nameof(IncomeTaxCoverage.TaxCode)]));
        }

        if (!Place().IsMatch(tax.Jurisdiction ?? string.Empty))
        {
            context.Result.Fail(new ValidationResult(S["Enter the jurisdiction, such as US, US-CA or CA-ON."], [nameof(IncomeTaxCoverage.Jurisdiction)]));
        }

        if (tax.CollectedBy is not null && !Place().IsMatch(tax.CollectedBy))
        {
            context.Result.Fail(new ValidationResult(S["Enter the jurisdiction that collects the tax, such as US-NY, or leave it empty."], [nameof(IncomeTaxCoverage.CollectedBy)]));
        }

        if (string.IsNullOrEmpty(tax.Category))
        {
            context.Result.Fail(new ValidationResult(S["The tax category is required."], [nameof(IncomeTaxCoverage.Category)]));
        }

        if (tax.EffectiveTo < tax.EffectiveFrom)
        {
            context.Result.Fail(new ValidationResult(S["The last day can't be before the first day."], [nameof(IncomeTaxCoverage.EffectiveTo)]));
        }
    }

    private static void Normalize(IncomeTaxCoverage tax)
    {
        tax.TaxCode = tax.TaxCode?.Trim().ToUpperInvariant();
        tax.Jurisdiction = tax.Jurisdiction?.Trim().ToUpperInvariant();
        tax.CollectedBy = string.IsNullOrWhiteSpace(tax.CollectedBy) ? null : tax.CollectedBy.Trim().ToUpperInvariant();
        tax.Category = tax.Category?.Trim();
        tax.ExceptJurisdictions = [.. (tax.ExceptJurisdictions ?? [])
            .Where(jurisdiction => !string.IsNullOrWhiteSpace(jurisdiction))
            .Select(jurisdiction => jurisdiction.Trim().ToUpperInvariant())
            .Distinct(StringComparer.Ordinal)];
    }

    [GeneratedRegex("^[A-Z]{2}(-[A-Z0-9]+)*$", RegexOptions.CultureInvariant)]
    private static partial Regex Place();
}
