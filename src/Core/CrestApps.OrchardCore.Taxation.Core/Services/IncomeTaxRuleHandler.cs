using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using CrestApps.Core.Data.YesSql.Indexes;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Core.Deployments;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.YesSql.Core.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Localization;
using OrchardCore.Modules;
using YesSql.Indexes;
using YesSql.Sql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Taxation.Core.Services;

/// <summary>
/// Stamps income tax rules and checks them: a code, a jurisdiction, a known method with what it needs, rates from 0 to
/// 100, amounts of zero or more, a share of another tax with its multiplier, and no two versions of one tax in effect
/// on the same day.
/// </summary>
public sealed class IncomeTaxRuleHandler : CatalogEntryHandlerBase<IncomeTaxRule>
{
    private readonly IClock _clock;
    private readonly IServiceProvider _services;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="IncomeTaxRuleHandler"/> class.
    /// </summary>
    /// <param name="clock">The clock.</param>
    /// <param name="services">The services, for the calculation methods and the other rules.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public IncomeTaxRuleHandler(IClock clock, IServiceProvider services, IStringLocalizer<IncomeTaxRuleHandler> stringLocalizer)
    {
        _clock = clock;
        _services = services;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override async Task InitializingAsync(InitializingContext<IncomeTaxRule> context, CancellationToken cancellationToken = default)
    {
        // A recipe or a deployment plan hands the values in; a page sets them itself and passes none.
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);
        ReadLegacyPayerRate(context.Model, context.Data);
        Normalize(context.Model);
        EnsureSource(context.Model);
        await KeepVerificationOnlyFromAsync(context.Model, context.Data);
    }

    /// <inheritdoc />
    public override Task InitializedAsync(InitializedContext<IncomeTaxRule> context, CancellationToken cancellationToken = default)
    {
        context.Model.CreatedUtc = _clock.UtcNow;

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public override async Task UpdatingAsync(UpdatingContext<IncomeTaxRule> context, CancellationToken cancellationToken = default)
    {
        CatalogDeploymentSerializer.Populate(context.Model, context.Data);
        ReadLegacyPayerRate(context.Model, context.Data);
        Normalize(context.Model);
        EnsureSource(context.Model);
        await KeepVerificationOnlyFromAsync(context.Model, context.Data);

        // The shipped evidence is about the shipped figures: a page's change, which hands no values in, ends it.
        if (context.Data is null)
        {
            context.Model.Evidence = IncomeTaxEvidence.None;
        }

        context.Model.ModifiedUtc = _clock.UtcNow;
    }

    // A recipe or deployment plan written before rules had PayerValue says RateFromRegistration instead.
    private static void ReadLegacyPayerRate(IncomeTaxRule rule, JsonNode data)
    {
        if (data is JsonObject values
            && !values.ContainsKey(nameof(IncomeTaxRule.PayerValue))
            && values.TryGetPropertyValue("RateFromRegistration", out var legacy)
            && legacy?.GetValueKind() == JsonValueKind.True)
        {
            rule.PayerValue = IncomeTaxPayerValueKinds.Rate;
        }
    }

    // A rule is checked as it is: any change clears the check, unless the values handed in carry one (the Verify action,
    // or a recipe or deployment plan of a rule checked where it was exported). A person who imports one must be allowed to
    // verify rules themselves; without a person (a new site's setup, a deployment from another site) it is kept.
    private async Task KeepVerificationOnlyFromAsync(IncomeTaxRule rule, JsonNode data)
    {
        if (data is JsonObject values && values.ContainsKey(nameof(IncomeTaxRule.VerifiedUtc)) && rule.VerifiedUtc is not null && await MayVerifyAsync())
        {
            rule.VerifiedUtc = DateTime.SpecifyKind(rule.VerifiedUtc.Value, DateTimeKind.Utc);

            return;
        }

        rule.VerifiedBy = null;
        rule.VerifiedUtc = null;
        rule.VerificationSource = null;
    }

    private async Task<bool> MayVerifyAsync()
        => _services.GetService<IHttpContextAccessor>()?.HttpContext?.User is not { Identity.IsAuthenticated: true } user
            || (_services.GetService<IAuthorizationService>() is { } authorization && await authorization.AuthorizeAsync(user, TaxationPermissions.VerifyIncomeTaxRules));

    // A rule saved or imported before rules had a source gets one from what it holds; a source with a method of its own
    // sets it, so a recipe can name the source alone.
    private void EnsureSource(IncomeTaxRule rule)
    {
        if (string.IsNullOrWhiteSpace(rule.Source))
        {
            rule.Source = IncomeTaxRuleSources.Infer(rule);
        }

        if (_services.GetService<IOptions<IncomeTaxRuleSourceOptions>>()?.Value.Sources.GetValueOrDefault(rule.Source) is not { } source)
        {
            // A source whose feature is off: its fields are unknown here, so the rule is kept as it is.
            return;
        }

        rule.Source = source.Name;

        if (source.Method is { } method)
        {
            rule.Method = method;
        }

        // The calculation reads every field whatever the source, so a field the source doesn't own is cleared; a share
        // of another tax is kept for validation to refuse, since dropping it would change the tax without a word.
        IncomeTaxRuleSources.ClearNotOwned(rule, source.Fields, nameof(IncomeTaxRule.ShareOfTaxCode));
    }

    /// <inheritdoc />
    public override Task LoadedAsync(LoadedContext<IncomeTaxRule> context, CancellationToken cancellationToken = default)
    {
        // A rule stored before rules had a source is read with one, for every editor and list.
        if (string.IsNullOrWhiteSpace(context.Model.Source))
        {
            context.Model.Source = IncomeTaxRuleSources.Infer(context.Model);
        }

        return Task.CompletedTask;
    }

    // Trims and upper-cases what a page, a recipe or a deployment plan typed.
    private static void Normalize(IncomeTaxRule rule)
    {
        rule.Name = rule.Name?.Trim();
        rule.TaxCode = rule.TaxCode?.Trim().ToUpperInvariant();
        rule.Jurisdiction = rule.Jurisdiction?.Trim().ToUpperInvariant();
        rule.CollectedBy = string.IsNullOrWhiteSpace(rule.CollectedBy) ? null : rule.CollectedBy.Trim().ToUpperInvariant();
        rule.ShareOfTaxCode = string.IsNullOrWhiteSpace(rule.ShareOfTaxCode) ? null : rule.ShareOfTaxCode.Trim().ToUpperInvariant();

        // A kind Taxation doesn't know is kept as typed, for validation to refuse.
        rule.PayerValue = string.IsNullOrWhiteSpace(rule.PayerValue) ? null : IncomeTaxPayerValueKinds.Find(rule.PayerValue) ?? rule.PayerValue.Trim();
        rule.ExceptJurisdictions = [.. (rule.ExceptJurisdictions ?? [])
            .Where(jurisdiction => !string.IsNullOrWhiteSpace(jurisdiction))
            .Select(jurisdiction => jurisdiction.Trim().ToUpperInvariant())
            .Distinct(StringComparer.Ordinal)];
        rule.IncomeKinds = [.. (rule.IncomeKinds ?? []).Distinct()];
        rule.ExclusiveGroup = string.IsNullOrWhiteSpace(rule.ExclusiveGroup) ? null : rule.ExclusiveGroup.Trim().ToUpperInvariant();
        rule.ElectionsFrom = string.IsNullOrWhiteSpace(rule.ElectionsFrom) ? null : rule.ElectionsFrom.Trim().ToUpperInvariant();
        rule.DeductedTaxCodes = Codes(rule.DeductedTaxCodes);
        rule.CreditedTaxCodes = Codes(rule.CreditedTaxCodes);
        rule.MaximumSharedWith = Codes(rule.MaximumSharedWith);
        rule.ThresholdIncomeOf = Codes(rule.ThresholdIncomeOf);

        static List<string> Codes(List<string> codes)
            => [.. (codes ?? [])
                .Where(code => !string.IsNullOrWhiteSpace(code))
                .Select(code => code.Trim().ToUpperInvariant())
                .Distinct(StringComparer.Ordinal)];
    }

    /// <inheritdoc />
    public override async Task ValidatingAsync(ValidatingContext<IncomeTaxRule> context, CancellationToken cancellationToken = default)
    {
        var rule = context.Model;

        Normalize(rule);

        if (string.IsNullOrEmpty(rule.Name))
        {
            context.Result.Fail(new ValidationResult(S["The name is required."], [nameof(IncomeTaxRule.Name)]));
        }

        if (string.IsNullOrEmpty(rule.TaxCode))
        {
            context.Result.Fail(new ValidationResult(S["The tax code is required."], [nameof(IncomeTaxRule.TaxCode)]));
        }

        if (string.IsNullOrEmpty(rule.Jurisdiction))
        {
            context.Result.Fail(new ValidationResult(S["The jurisdiction is required."], [nameof(IncomeTaxRule.Jurisdiction)]));
        }

        if (string.IsNullOrEmpty(rule.Category))
        {
            context.Result.Fail(new ValidationResult(S["Choose the tax category whose income is taxed."], [nameof(IncomeTaxRule.Category)]));
        }

        if (rule.ShareOfTaxCode is not null && !string.Equals(rule.Source, IncomeTaxRuleSources.ShareOfTax, StringComparison.OrdinalIgnoreCase))
        {
            context.Result.Fail(new ValidationResult(S["Only a share of another tax names another tax's code. Add it as a share of another tax."], [nameof(IncomeTaxRule.ShareOfTaxCode)]));
        }
        else if (string.Equals(rule.Source, IncomeTaxRuleSources.ShareOfTax, StringComparison.OrdinalIgnoreCase))
        {
            // A share takes another tax's amount; it needs no method of its own.
            if (rule.ShareOfTaxCode is null)
            {
                context.Result.Fail(new ValidationResult(S["Enter the code of the tax this is a share of."], [nameof(IncomeTaxRule.ShareOfTaxCode)]));
            }

            if (rule.ShareMultiplier is not > 0)
            {
                context.Result.Fail(new ValidationResult(S["A share of another tax needs a multiplier above zero."], [nameof(IncomeTaxRule.ShareMultiplier)]));
            }

            // Only when both codes are entered: two empty codes are already reported as missing.
            if (!string.IsNullOrEmpty(rule.ShareOfTaxCode) && !string.IsNullOrEmpty(rule.TaxCode) && string.Equals(rule.ShareOfTaxCode, rule.TaxCode, StringComparison.Ordinal))
            {
                context.Result.Fail(new ValidationResult(S["A tax can't be a share of itself."], [nameof(IncomeTaxRule.ShareOfTaxCode)]));
            }
        }
        else
        {
            ValidateMethod(context, rule);
        }

        ValidatePayerValue(context, rule);

        if (rule.Rate is < 0 or > 100 || rule.SupplementalRate is < 0 or > 100 || rule.SupplementalExcessRate is < 0 or > 100 || (rule.SupplementalRates ?? []).Values.Any(rate => rate is < 0 or > 100))
        {
            context.Result.Fail(new ValidationResult(S["A rate is a percent from 0 to 100."], [nameof(IncomeTaxRule.Rate)]));
        }

        if (rule.ResidentCreditMaximumShare is < 0 or > 100)
        {
            context.Result.Fail(new ValidationResult(S["The most another place's tax takes off is a percent from 0 to 100."], [nameof(IncomeTaxRule.ResidentCreditMaximumShare)]));
        }

        if (rule.FixedAmount is < 0 || rule.WageBase is < 0 || rule.AllowanceAmount is < 0 || rule.ExemptionAllowance is < 0 || rule.WageThreshold is < 0 || rule.SupplementalExcessThreshold is < 0 || rule.YearlyExemption is < 0 || rule.YearlyMaximum is < 0
            || rule.MonthlyAmount is < 0 || rule.MonthlyThreshold is < 0 || rule.PaymentThreshold is < 0 || rule.WeeklyMaximum is < 0 || rule.HourlyAmount is < 0 || rule.QuarterlyAmount is < 0 || rule.WeeklyAmount is < 0 || rule.NewPayerValue is < 0 || rule.MinimumEmployees is < 0 || rule.MaximumEmployees is < 0)
        {
            context.Result.Fail(new ValidationResult(S["An amount is zero or more."], [nameof(IncomeTaxRule.WageBase)]));
        }

        if (rule.EffectiveFrom == default)
        {
            context.Result.Fail(new ValidationResult(S["Give the first day the rule applies."], [nameof(IncomeTaxRule.EffectiveFrom)]));
        }

        if (rule.EffectiveTo is { } to && to < rule.EffectiveFrom)
        {
            context.Result.Fail(new ValidationResult(S["The last day is before the first day."], [nameof(IncomeTaxRule.EffectiveTo)]));
        }

        if (!string.IsNullOrEmpty(rule.TaxCode) && _services.GetService<IncomeTaxRuleStore>() is { } store)
        {
            var stored = await store.GetAllAsync(cancellationToken);

            if (FindCircle(rule, stored) is { } circle)
            {
                context.Result.Fail(new ValidationResult(S["{0} and {1} are each worked out from the other. Remove one of the two.", rule.TaxCode, circle], [nameof(IncomeTaxRule.DeductedTaxCodes)]));
            }

            var overlapping = stored.FirstOrDefault(other => other.ItemId != rule.ItemId
                && other.TaxCode == rule.TaxCode
                && other.Enabled && rule.Enabled
                && other.EffectiveFrom <= (rule.EffectiveTo ?? DateOnly.MaxValue)
                && rule.EffectiveFrom <= (other.EffectiveTo ?? DateOnly.MaxValue));

            if (overlapping is not null)
            {
                context.Result.Fail(new ValidationResult(S["Another version of {0} is in effect on some of the same days ({1}). Give it a last day first.", rule.TaxCode, overlapping.Name], [nameof(IncomeTaxRule.EffectiveFrom)]));
            }
        }
    }

    // The tax that reads this one while this one reads it, through any number of taxes in effect on the same days.
    private static string FindCircle(IncomeTaxRule rule, IEnumerable<IncomeTaxRule> stored)
    {
        static IEnumerable<string> Reads(IncomeTaxRule rule)
            => (rule.DeductedTaxCodes ?? []).Concat(rule.CreditedTaxCodes ?? []).Append(rule.ShareOfTaxCode).Where(code => !string.IsNullOrEmpty(code));

        var others = stored.Where(other => other.ItemId != rule.ItemId && other.Enabled
            && other.EffectiveFrom <= (rule.EffectiveTo ?? DateOnly.MaxValue)
            && rule.EffectiveFrom <= (other.EffectiveTo ?? DateOnly.MaxValue)).ToLookup(other => other.TaxCode ?? string.Empty, StringComparer.OrdinalIgnoreCase);
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pending = new Stack<string>(Reads(rule));

        while (pending.TryPop(out var code))
        {
            if (!visited.Add(code))
            {
                continue;
            }

            foreach (var read in others[code].SelectMany(Reads))
            {
                if (string.Equals(read, rule.TaxCode, StringComparison.OrdinalIgnoreCase))
                {
                    return code;
                }

                pending.Push(read);
            }
        }

        return null;
    }

    // Each payer's own value replaces one amount: the rate of a percentage rule, the amount for an hour or the multiplier
    // of a share. The part of the employee's tax a payer pays itself needs a tax the employee pays.
    private void ValidatePayerValue(ValidatingContext<IncomeTaxRule> context, IncomeTaxRule rule)
    {
        if (rule.PayerValue is null)
        {
            return;
        }

        var isShare = string.Equals(rule.Source, IncomeTaxRuleSources.ShareOfTax, StringComparison.OrdinalIgnoreCase);

        if (IncomeTaxPayerValueKinds.Find(rule.PayerValue) is not { } kind)
        {
            context.Result.Fail(new ValidationResult(S["Each payer's own value is a rate, a multiplier, an amount for each hour or the part of the employee's tax the payer pays."], [nameof(IncomeTaxRule.PayerValue)]));
        }
        else if (kind == IncomeTaxPayerValueKinds.Multiplier && !isShare)
        {
            context.Result.Fail(new ValidationResult(S["Only a share of another tax takes each payer's own multiplier."], [nameof(IncomeTaxRule.PayerValue)]));
        }
        else if (kind == IncomeTaxPayerValueKinds.PaidShare && (isShare || rule.Payer != IncomeTaxPayer.Employee))
        {
            context.Result.Fail(new ValidationResult(S["Only a tax the employee pays can be paid by the payer instead."], [nameof(IncomeTaxRule.PayerValue)]));
        }
        else if (kind == IncomeTaxPayerValueKinds.HourlyAmount && !string.Equals(rule.Source, IncomeTaxRuleSources.FixedAmount, StringComparison.OrdinalIgnoreCase))
        {
            context.Result.Fail(new ValidationResult(S["Only a rule of a fixed amount takes each payer's own amount for an hour."], [nameof(IncomeTaxRule.PayerValue)]));
        }
        else if (kind == IncomeTaxPayerValueKinds.Rate
            && (isShare || _services.GetService<ITaxCalculationMethodProvider>()?.GetMethod(rule.Method) is not { } method || !method.Inputs.HasFlag(TaxCalculationMethodInputs.Rate)))
        {
            context.Result.Fail(new ValidationResult(S["Only a rule worked out at a rate takes each payer's own rate."], [nameof(IncomeTaxRule.PayerValue)]));
        }
    }

    private void ValidateMethod(ValidatingContext<IncomeTaxRule> context, IncomeTaxRule rule)
    {
        var withholding = _services.GetServices<IIncomeTaxWithholdingMethod>().FirstOrDefault(candidate => string.Equals(candidate.Name, rule.Method, StringComparison.OrdinalIgnoreCase));
        var method = withholding is null ? _services.GetService<ITaxCalculationMethodProvider>()?.GetMethod(rule.Method) : null;

        if (withholding is not null)
        {
            foreach (var table in withholding.Tables.Where(table => table.Required && string.IsNullOrEmpty(rule.Tables?.GetValueOrDefault(table.Key))))
            {
                context.Result.Fail(new ValidationResult(S["The method needs the tax table {0}.", table.Label.Value], [nameof(IncomeTaxRule.Tables)]));
            }

            return;
        }

        if (method is null)
        {
            context.Result.Fail(new ValidationResult(S["Choose a calculation method."], [nameof(IncomeTaxRule.Method)]));

            return;
        }

        if (method.Inputs.HasFlag(TaxCalculationMethodInputs.Rate) && rule.Rate is null && rule.PayerValue != IncomeTaxPayerValueKinds.Rate)
        {
            context.Result.Fail(new ValidationResult(S["Enter the rate, or use the payer's own rate."], [nameof(IncomeTaxRule.Rate)]));
        }

        if (method.Inputs.HasFlag(TaxCalculationMethodInputs.FixedAmount) && rule.FixedAmount is null && rule.HourlyAmount is null && rule.QuarterlyAmount is null && rule.WeeklyAmount is null && rule.MonthlyAmount is null && !IncomeTaxLocalCodes.Has(rule) && rule.PayerValue != IncomeTaxPayerValueKinds.HourlyAmount)
        {
            context.Result.Fail(new ValidationResult(S["Enter the amount each pay, each hour, each month or each quarter."], [nameof(IncomeTaxRule.FixedAmount)]));
        }

        if (method.Inputs.HasFlag(TaxCalculationMethodInputs.TaxTable) && string.IsNullOrEmpty(rule.TaxTableId))
        {
            context.Result.Fail(new ValidationResult(S["Choose the tax table."], [nameof(IncomeTaxRule.TaxTableId)]));
        }
    }
}
