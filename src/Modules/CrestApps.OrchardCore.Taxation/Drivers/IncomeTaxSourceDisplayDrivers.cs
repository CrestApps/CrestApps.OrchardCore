using CrestApps.Core.Services;
using CrestApps.OrchardCore.Taxation.Core.Drivers;
using CrestApps.OrchardCore.Taxation.Core.Models;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using CrestApps.OrchardCore.Taxation.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Taxation.Drivers;

/// <summary>
/// A flat rate rule's fields: the rate (or the payer's own) and the yearly wage base, threshold, exemption and maximum.
/// </summary>
internal sealed class IncomeTaxFlatRateDisplayDriver : IncomeTaxRuleSourceDisplayDriver
{
    private static readonly LocalizationSource _rateSource = LocalizationSource.Create<IncomeTaxFlatRateDisplayDriver>("Rate");

    public IncomeTaxFlatRateDisplayDriver(IStringLocalizer<IncomeTaxFlatRateDisplayDriver> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    protected override string Source
        => IncomeTaxRuleSources.FlatRate;

    public override IDisplayResult Edit(IncomeTaxRule rule, BuildEditorContext context)
        => Initialize<IncomeTaxFlatRateViewModel>("IncomeTaxFlatRate_Edit", model =>
        {
            model.Rate = Text(rule.Rate);
            model.PayerValue = rule.PayerValue;
            model.NewPayerValue = Text(rule.NewPayerValue);
            model.WageBase = Text(rule.WageBase);
            model.WageThreshold = Text(rule.WageThreshold);
            model.YearlyExemption = Text(rule.YearlyExemption);
            model.YearlyMaximum = Text(rule.YearlyMaximum);
            model.ExemptionAllowance = Text(rule.ExemptionAllowance);
            model.PaymentThreshold = Text(rule.PaymentThreshold);
            model.WeeklyMaximum = Text(rule.WeeklyMaximum);
            model.ProratedByMonths = rule.ProratedByMonths;
            model.MaximumSharedWith = CodesText(rule.MaximumSharedWith);
            model.ThresholdIncomeOf = CodesText(rule.ThresholdIncomeOf);
            model.UsesElections = rule.UsesElections;
            model.ResidentCredit = rule.ResidentCredit.ToString();
            model.ResidentCreditMaximumShare = Text(rule.ResidentCreditMaximumShare);
        }).Location(l => l.Zone("Content", "5").Card(_rateSource, "20"));

    public override async Task<IDisplayResult> UpdateAsync(IncomeTaxRule rule, UpdateEditorContext context)
    {
        var model = new IncomeTaxFlatRateViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        ClearAmounts(rule);
        rule.Method = TaxCalculationMethodNames.Percentage;
        rule.Rate = Number(model.Rate, nameof(model.Rate), context);
        rule.PayerValue = IncomeTaxPayerValueKinds.Find(model.PayerValue);
        rule.NewPayerValue = rule.PayerValue == IncomeTaxPayerValueKinds.Rate ? Number(model.NewPayerValue, nameof(model.NewPayerValue), context) : null;
        rule.WageBase = Number(model.WageBase, nameof(model.WageBase), context);
        rule.WageThreshold = Number(model.WageThreshold, nameof(model.WageThreshold), context);
        rule.YearlyExemption = Number(model.YearlyExemption, nameof(model.YearlyExemption), context);
        rule.YearlyMaximum = Number(model.YearlyMaximum, nameof(model.YearlyMaximum), context);
        rule.ExemptionAllowance = Number(model.ExemptionAllowance, nameof(model.ExemptionAllowance), context);
        rule.PaymentThreshold = Number(model.PaymentThreshold, nameof(model.PaymentThreshold), context);
        rule.WeeklyMaximum = Number(model.WeeklyMaximum, nameof(model.WeeklyMaximum), context);
        rule.ProratedByMonths = model.ProratedByMonths;
        rule.MaximumSharedWith = Codes(model.MaximumSharedWith);
        rule.ThresholdIncomeOf = Codes(model.ThresholdIncomeOf);
        rule.UsesElections = model.UsesElections;
        rule.ResidentCredit = Choice<IncomeTaxResidentCredit>(model.ResidentCredit);
        rule.ResidentCreditMaximumShare = Number(model.ResidentCreditMaximumShare, nameof(model.ResidentCreditMaximumShare), context);

        return Edit(rule, context);
    }
}

/// <summary>
/// A share of another tax's fields: which tax, how many times it, and the yearly maximum.
/// </summary>
internal sealed class IncomeTaxShareOfTaxDisplayDriver : IncomeTaxRuleSourceDisplayDriver
{
    private static readonly LocalizationSource _shareOfAnotherTaxSource = LocalizationSource.Create<IncomeTaxShareOfTaxDisplayDriver>("Share of another tax");

    public IncomeTaxShareOfTaxDisplayDriver(IStringLocalizer<IncomeTaxShareOfTaxDisplayDriver> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    protected override string Source
        => IncomeTaxRuleSources.ShareOfTax;

    public override IDisplayResult Edit(IncomeTaxRule rule, BuildEditorContext context)
        => Initialize<IncomeTaxShareOfTaxViewModel>("IncomeTaxShareOfTax_Edit", model =>
        {
            model.ShareOfTaxCode = rule.ShareOfTaxCode;
            model.ShareMultiplier = Text(rule.ShareMultiplier);
            model.PayerMultiplier = rule.PayerValue == IncomeTaxPayerValueKinds.Multiplier;
            model.YearlyMaximum = Text(rule.YearlyMaximum);
            model.ProratedByMonths = rule.ProratedByMonths;
            model.MaximumSharedWith = CodesText(rule.MaximumSharedWith);
        }).Location(l => l.Zone("Content", "5").Card(_shareOfAnotherTaxSource, "20"));

    public override async Task<IDisplayResult> UpdateAsync(IncomeTaxRule rule, UpdateEditorContext context)
    {
        var model = new IncomeTaxShareOfTaxViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        ClearAmounts(rule);
        rule.Method = TaxCalculationMethodNames.Percentage;
        rule.ShareOfTaxCode = string.IsNullOrWhiteSpace(model.ShareOfTaxCode) ? null : model.ShareOfTaxCode;
        rule.ShareMultiplier = Number(model.ShareMultiplier, nameof(model.ShareMultiplier), context);
        rule.PayerValue = model.PayerMultiplier ? IncomeTaxPayerValueKinds.Multiplier : null;
        rule.YearlyMaximum = Number(model.YearlyMaximum, nameof(model.YearlyMaximum), context);
        rule.ProratedByMonths = model.ProratedByMonths;
        rule.MaximumSharedWith = Codes(model.MaximumSharedWith);

        return Edit(rule, context);
    }
}

/// <summary>
/// A tax table rule's fields: the table method and table, the wage base, whether it works on a year's income with the
/// person's election, and how supplemental income is withheld.
/// </summary>
internal sealed class IncomeTaxTableDisplayDriver : IncomeTaxRuleSourceDisplayDriver
{
    private static readonly LocalizationSource _tableSource = LocalizationSource.Create<IncomeTaxTableDisplayDriver>("Table");
    private static readonly LocalizationSource _bonusesAndCommissionsSource = LocalizationSource.Create<IncomeTaxTableDisplayDriver>("Bonuses and commissions");

    private readonly TaxCalculationMethodOptions _methods;
    private readonly ITaxCalculationMethodProvider _methodProvider;
    private readonly INamedCatalog<TaxTable> _tables;

    public IncomeTaxTableDisplayDriver(
        IOptions<TaxCalculationMethodOptions> methods,
        ITaxCalculationMethodProvider methodProvider,
        INamedCatalog<TaxTable> tables,
        IStringLocalizer<IncomeTaxTableDisplayDriver> stringLocalizer)
        : base(stringLocalizer)
    {
        _methods = methods.Value;
        _methodProvider = methodProvider;
        _tables = tables;
    }

    protected override string Source
        => IncomeTaxRuleSources.TaxTable;

    public override IDisplayResult Edit(IncomeTaxRule rule, BuildEditorContext context)
        => Combine(
            Initialize<IncomeTaxTableViewModel>("IncomeTaxTable_Edit", async model =>
            {
                Populate(model, rule);

                // Only the methods that work on a table: the rate and amount methods are sources of their own.
                model.Methods = [.. _methods.Methods.Values
                    .Where(method => _methodProvider.GetMethod(method.Name) is { } calculation && calculation.Inputs.HasFlag(TaxCalculationMethodInputs.TaxTable))
                    .Select(method => new SelectListItem(method.DisplayName?.Value ?? method.Name, method.Name, string.Equals(method.Name, rule.Method, StringComparison.OrdinalIgnoreCase)))];
                model.Tables = [.. (await _tables.GetAllAsync())
                    .OrderBy(table => table.Name, StringComparer.CurrentCultureIgnoreCase)
                    .Select(table => new SelectListItem(table.Name, table.ItemId, table.ItemId == rule.TaxTableId))];
            }).Location(l => l.Zone("Content", "5").Card(_tableSource, "20")),
            Initialize<IncomeTaxTableViewModel>("IncomeTaxTableSupplemental_Edit", model => Populate(model, rule))
                .Location(l => l.Zone("Content", "6").Card(_bonusesAndCommissionsSource, "25")));

    private static void Populate(IncomeTaxTableViewModel model, IncomeTaxRule rule)
    {
        model.Method = rule.Method;
        model.TaxTableId = rule.TaxTableId;
        model.WageBase = Text(rule.WageBase);
        model.Annualize = rule.Annualize;
        model.UsesElections = rule.UsesElections;
        model.AllowanceAmount = Text(rule.AllowanceAmount);
        model.SupplementalRate = Text(rule.SupplementalRate);
        model.SupplementalExcessRate = Text(rule.SupplementalExcessRate);
        model.SupplementalExcessThreshold = Text(rule.SupplementalExcessThreshold);
        model.SupplementalRates = RateLines(rule.SupplementalRates);
        model.SupplementalBasis = rule.SupplementalBasis.ToString();
        model.ResidentCredit = rule.ResidentCredit.ToString();
    }

    public override async Task<IDisplayResult> UpdateAsync(IncomeTaxRule rule, UpdateEditorContext context)
    {
        var model = new IncomeTaxTableViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        ClearAmounts(rule);
        rule.Method = string.IsNullOrEmpty(model.Method) ? TaxCalculationMethodNames.TaxTable : model.Method;
        rule.TaxTableId = string.IsNullOrEmpty(model.TaxTableId) ? null : model.TaxTableId;
        rule.WageBase = Number(model.WageBase, nameof(model.WageBase), context);
        rule.Annualize = model.Annualize;
        rule.UsesElections = model.UsesElections;
        rule.AllowanceAmount = Number(model.AllowanceAmount, nameof(model.AllowanceAmount), context);
        rule.SupplementalRate = Number(model.SupplementalRate, nameof(model.SupplementalRate), context);
        rule.SupplementalExcessRate = Number(model.SupplementalExcessRate, nameof(model.SupplementalExcessRate), context);
        rule.SupplementalExcessThreshold = Number(model.SupplementalExcessThreshold, nameof(model.SupplementalExcessThreshold), context);
        rule.SupplementalRates = Rates(model.SupplementalRates, nameof(model.SupplementalRates), context);
        rule.SupplementalBasis = Choice<IncomeTaxSupplementalBasis>(model.SupplementalBasis);
        rule.ResidentCredit = Choice<IncomeTaxResidentCredit>(model.ResidentCredit);

        return Edit(rule, context);
    }
}

/// <summary>
/// A fixed amount rule's fields: the amount each pay and the yearly maximum.
/// </summary>
internal sealed class IncomeTaxFixedAmountDisplayDriver : IncomeTaxRuleSourceDisplayDriver
{
    private static readonly LocalizationSource _amountSource = LocalizationSource.Create<IncomeTaxFixedAmountDisplayDriver>("Amount");

    public IncomeTaxFixedAmountDisplayDriver(IStringLocalizer<IncomeTaxFixedAmountDisplayDriver> stringLocalizer)
        : base(stringLocalizer)
    {
    }

    protected override string Source
        => IncomeTaxRuleSources.FixedAmount;

    public override IDisplayResult Edit(IncomeTaxRule rule, BuildEditorContext context)
        => Initialize<IncomeTaxFixedAmountViewModel>("IncomeTaxFixedAmount_Edit", model =>
        {
            model.FixedAmount = Text(rule.FixedAmount);
            model.HourlyAmount = Text(rule.HourlyAmount);
            model.QuarterlyAmount = Text(rule.QuarterlyAmount);
            model.WeeklyAmount = Text(rule.WeeklyAmount);
            model.MonthlyAmount = Text(rule.MonthlyAmount);
            model.MonthlyThreshold = Text(rule.MonthlyThreshold);
            model.PayerValue = rule.PayerValue;
            model.YearlyMaximum = Text(rule.YearlyMaximum);
            model.UsesElections = rule.UsesElections;
        }).Location(l => l.Zone("Content", "5").Card(_amountSource, "20"));

    public override async Task<IDisplayResult> UpdateAsync(IncomeTaxRule rule, UpdateEditorContext context)
    {
        var model = new IncomeTaxFixedAmountViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        // The amounts of each local place come from an official list, not from this page.
        var places = rule.Parameters;

        ClearAmounts(rule);
        rule.Parameters = places;
        rule.Method = TaxCalculationMethodNames.FixedAmount;
        rule.FixedAmount = Number(model.FixedAmount, nameof(model.FixedAmount), context);
        rule.HourlyAmount = Number(model.HourlyAmount, nameof(model.HourlyAmount), context);
        rule.QuarterlyAmount = Number(model.QuarterlyAmount, nameof(model.QuarterlyAmount), context);
        rule.WeeklyAmount = Number(model.WeeklyAmount, nameof(model.WeeklyAmount), context);
        rule.MonthlyAmount = Number(model.MonthlyAmount, nameof(model.MonthlyAmount), context);
        rule.MonthlyThreshold = Number(model.MonthlyThreshold, nameof(model.MonthlyThreshold), context);
        rule.UsesElections = model.UsesElections;
        rule.PayerValue = IncomeTaxPayerValueKinds.Find(model.PayerValue);
        rule.YearlyMaximum = Number(model.YearlyMaximum, nameof(model.YearlyMaximum), context);

        return Edit(rule, context);
    }
}

/// <summary>
/// The fields of a rule whose source is a country pack's withholding method (Form W-4, the CRA's formulas, Quebec's
/// TP-1015): the method's own tables and amounts, the person's election, and supplemental income unless the method
/// works it out itself. It edits every source registered with a withholding method, so a pack that adds one gets its
/// editor without writing a driver; a pack that needs more adds its own driver for its source.
/// </summary>
internal sealed class IncomeTaxWithholdingDisplayDriver : IncomeTaxRuleSourceDisplayDriver
{
    private static readonly LocalizationSource _bonusesAndCommissionsSource = LocalizationSource.Create<IncomeTaxWithholdingDisplayDriver>("Bonuses and commissions");

    private readonly IncomeTaxRuleSourceOptions _sources;
    private readonly IEnumerable<IIncomeTaxWithholdingMethod> _methods;
    private readonly INamedCatalog<TaxTable> _tables;
    private readonly IStringLocalizerFactory _localizerFactory;

    public IncomeTaxWithholdingDisplayDriver(
        IOptions<IncomeTaxRuleSourceOptions> sources,
        IEnumerable<IIncomeTaxWithholdingMethod> methods,
        INamedCatalog<TaxTable> tables,
        IStringLocalizerFactory localizerFactory,
        IStringLocalizer<IncomeTaxWithholdingDisplayDriver> stringLocalizer)
        : base(stringLocalizer)
    {
        _sources = sources.Value;
        _methods = methods;
        _tables = tables;
        _localizerFactory = localizerFactory;
    }

    // Every source registered with a withholding method, rather than one source.
    protected override string Source
        => null;

    public override bool CanHandleModel(IncomeTaxRule rule)
        => GetMethod(rule) is not null;

    // A source whose pack edits it with its own driver isn't edited here too.

    public override IDisplayResult Edit(IncomeTaxRule rule, BuildEditorContext context)
    {
        var method = GetMethod(rule);

        return Combine(
            Initialize<IncomeTaxWithholdingViewModel>("IncomeTaxWithholding_Edit", async model =>
            {
                Populate(model, rule, method);

                model.TableInputs = [.. method.Tables.Select(table => (table.Key, _localizerFactory.Localize(table.Label).Value, table.Required))];
                model.ParameterInputs = [.. method.Parameters.Select(parameter => (parameter.Key, _localizerFactory.Localize(parameter.Label).Value, parameter.Required))];
                model.Tables = new Dictionary<string, string>(rule.Tables ?? [], StringComparer.Ordinal);
                model.Parameters = (rule.Parameters ?? []).ToDictionary(pair => pair.Key, pair => Text(pair.Value), StringComparer.Ordinal);
                model.ShowDeductedTaxCodes = Owns(rule, nameof(IncomeTaxRule.DeductedTaxCodes));
                model.DeductedTaxCodes = string.Join(", ", rule.DeductedTaxCodes ?? []);
                model.ShowCreditedTaxCodes = Owns(rule, nameof(IncomeTaxRule.CreditedTaxCodes));
                model.CreditedTaxCodes = string.Join(", ", rule.CreditedTaxCodes ?? []);
                model.AvailableTables = [.. (await _tables.GetAllAsync())
                    .OrderBy(table => table.Name, StringComparer.CurrentCultureIgnoreCase)
                    .Select(table => new SelectListItem(table.Name, table.ItemId))];
            }).Location(l => l.Zone("Content", "5").Card(_localizerFactory.Localize(method.DisplayName).Value, "20")),
            Initialize<IncomeTaxWithholdingViewModel>("IncomeTaxWithholdingSupplemental_Edit", model => Populate(model, rule, method))
                .Location(l => l.Zone("Content", "6").Card(_bonusesAndCommissionsSource, "25"))
                .RenderWhen(() => Task.FromResult(!method.HandlesSupplementalIncome)));
    }

    private void Populate(IncomeTaxWithholdingViewModel model, IncomeTaxRule rule, IIncomeTaxWithholdingMethod method)
    {
        model.MethodDisplayName = _localizerFactory.Localize(method.DisplayName).Value;
        model.HandlesSupplementalIncome = method.HandlesSupplementalIncome;
        model.UsesElections = rule.UsesElections;
        model.AllowanceAmount = Text(rule.AllowanceAmount);
        model.SupplementalRate = Text(rule.SupplementalRate);
        model.SupplementalExcessRate = Text(rule.SupplementalExcessRate);
        model.SupplementalExcessThreshold = Text(rule.SupplementalExcessThreshold);
        model.SupplementalRates = RateLines(rule.SupplementalRates);
        model.SupplementalBasis = rule.SupplementalBasis.ToString();
        model.ResidentCredit = rule.ResidentCredit.ToString();
    }

    public override async Task<IDisplayResult> UpdateAsync(IncomeTaxRule rule, UpdateEditorContext context)
    {
        var method = GetMethod(rule);
        var model = new IncomeTaxWithholdingViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        // Every amount is cleared first: a wage base or a yearly maximum left from another kind of rule would still cap
        // the withholding, unseen.
        ClearAmounts(rule);
        rule.Method = method.Name;
        rule.UsesElections = model.UsesElections;
        rule.AllowanceAmount = Number(model.AllowanceAmount, nameof(model.AllowanceAmount), context);
        rule.SupplementalRate = method.HandlesSupplementalIncome ? null : Number(model.SupplementalRate, nameof(model.SupplementalRate), context);
        rule.SupplementalExcessRate = method.HandlesSupplementalIncome ? null : Number(model.SupplementalExcessRate, nameof(model.SupplementalExcessRate), context);
        rule.SupplementalExcessThreshold = method.HandlesSupplementalIncome ? null : Number(model.SupplementalExcessThreshold, nameof(model.SupplementalExcessThreshold), context);
        rule.ResidentCredit = Choice<IncomeTaxResidentCredit>(model.ResidentCredit);

        if (!method.HandlesSupplementalIncome)
        {
            rule.SupplementalRates = Rates(model.SupplementalRates, nameof(model.SupplementalRates), context);
            rule.SupplementalBasis = Choice<IncomeTaxSupplementalBasis>(model.SupplementalBasis);
        }

        if (Owns(rule, nameof(IncomeTaxRule.DeductedTaxCodes)))
        {
            rule.DeductedTaxCodes = Codes(model.DeductedTaxCodes);
        }

        if (Owns(rule, nameof(IncomeTaxRule.CreditedTaxCodes)))
        {
            rule.CreditedTaxCodes = Codes(model.CreditedTaxCodes);
        }

        foreach (var table in method.Tables)
        {
            if (model.Tables?.GetValueOrDefault(table.Key) is { Length: > 0 } tableId)
            {
                rule.Tables[table.Key] = tableId;
            }
        }

        foreach (var parameter in method.Parameters)
        {
            if (Number(model.Parameters?.GetValueOrDefault(parameter.Key), nameof(model.Parameters), context) is { } amount)
            {
                rule.Parameters[parameter.Key] = amount;
            }
        }

        return Edit(rule, context);
    }

    // Whether the rule's source holds a field only some methods read, such as the taxes a state certificate deducts.
    private bool Owns(IncomeTaxRule rule, string field)
        => rule?.Source is { } name && _sources.Sources.TryGetValue(name, out var source) && source.Fields.Contains(field);

    // The withholding method of the rule's source, when its source names one that is on.
    private IIncomeTaxWithholdingMethod GetMethod(IncomeTaxRule rule)
        => rule?.Source is { } name && _sources.Sources.TryGetValue(name, out var source) && source.UsesWithholdingEditor && source.Method is { } methodName
            ? _methods.FirstOrDefault(method => string.Equals(method.Name, methodName, StringComparison.OrdinalIgnoreCase))
            : null;
}
