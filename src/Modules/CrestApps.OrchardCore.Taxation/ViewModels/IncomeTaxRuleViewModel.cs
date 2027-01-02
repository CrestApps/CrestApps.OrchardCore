using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Taxation.ViewModels;

/// <summary>
/// The fields every income tax rule has, whatever its source: what the tax is, where it applies, who pays and when.
/// </summary>
public class IncomeTaxRuleViewModel
{
    public string Name { get; set; }

    public string TaxCode { get; set; }

    public string Jurisdiction { get; set; }

    public string CollectedBy { get; set; }

    public string ExceptJurisdictions { get; set; }

    public bool ByPlaceOfWork { get; set; }

    public string Residency { get; set; }

    public string ExclusiveGroup { get; set; }

    public int GroupPriority { get; set; }

    public string ElectionsFrom { get; set; }

    public string Category { get; set; }

    public string[] IncomeKinds { get; set; } = [];

    public string Payer { get; set; }

    public DateOnly? EffectiveFrom { get; set; }

    public DateOnly? EffectiveTo { get; set; }

    public bool EndsForGood { get; set; }

    public bool Enabled { get; set; }

    public int? MinimumEmployees { get; set; }

    public int? MaximumEmployees { get; set; }

    public string Program { get; set; }

    [BindNever]
    public string SourceDisplayName { get; set; }

    [BindNever]
    public string SourceDescription { get; set; }

    [BindNever]
    public IList<string> DroppedOnSave { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> Categories { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> AvailableIncomeKinds { get; set; } = [];
}

/// <summary>
/// A flat rate rule: a rate on the income within a wage base, above a threshold, after an exemption, up to a maximum.
/// </summary>
public class IncomeTaxFlatRateViewModel
{
    public string Rate { get; set; }

    /// <summary>
    /// Gets or sets each payer's own value: empty, a rate or the part of the employee's tax the payer pays.
    /// </summary>
    public string PayerValue { get; set; }

    public string NewPayerValue { get; set; }

    public string PaymentThreshold { get; set; }

    public string WeeklyMaximum { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the tax is owed for some months of a year, by the person's certificate.
    /// </summary>
    public bool ProratedByMonths { get; set; }

    /// <summary>
    /// Gets or sets the codes of the taxes that count toward the yearly maximum too, apart by commas.
    /// </summary>
    public string MaximumSharedWith { get; set; }

    /// <summary>
    /// Gets or sets the codes of the taxes whose income a prorated threshold counts, apart by commas.
    /// </summary>
    public string ThresholdIncomeOf { get; set; }

    public string WageBase { get; set; }

    public string WageThreshold { get; set; }

    public string YearlyExemption { get; set; }

    public string YearlyMaximum { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the person's certificate can exempt them or add to the tax.
    /// </summary>
    public bool UsesElections { get; set; }

    public string ExemptionAllowance { get; set; }

    public string ResidentCredit { get; set; }

    public string ResidentCreditMaximumShare { get; set; }
}

/// <summary>
/// A rule that is a multiple of another tax of the same pay.
/// </summary>
public class IncomeTaxShareOfTaxViewModel
{
    public string ShareOfTaxCode { get; set; }

    public string ShareMultiplier { get; set; }

    public bool PayerMultiplier { get; set; }

    public string YearlyMaximum { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the tax is owed for some months of a year, by the person's certificate.
    /// </summary>
    public bool ProratedByMonths { get; set; }

    /// <summary>
    /// Gets or sets the codes of the taxes that count toward the yearly maximum too, apart by commas.
    /// </summary>
    public string MaximumSharedWith { get; set; }
}

/// <summary>
/// A rule worked out on a tax table or progressive brackets.
/// </summary>
public class IncomeTaxTableViewModel
{
    public string Method { get; set; }

    public string TaxTableId { get; set; }

    public string WageBase { get; set; }

    public bool Annualize { get; set; }

    public bool UsesElections { get; set; }

    public string AllowanceAmount { get; set; }

    public string SupplementalRate { get; set; }

    public string SupplementalExcessRate { get; set; }

    public string SupplementalExcessThreshold { get; set; }

    /// <summary>
    /// Gets or sets the flat rates of kinds of supplemental income with their own, a kind and a percent on each line.
    /// </summary>
    public string SupplementalRates { get; set; }

    public string SupplementalBasis { get; set; }

    public string ResidentCredit { get; set; }

    [BindNever]
    public IList<SelectListItem> Methods { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> Tables { get; set; } = [];
}

/// <summary>
/// A rule of the same amount each pay.
/// </summary>
public class IncomeTaxFixedAmountViewModel
{
    public string FixedAmount { get; set; }

    public string HourlyAmount { get; set; }

    public string QuarterlyAmount { get; set; }

    public string WeeklyAmount { get; set; }

    public string MonthlyAmount { get; set; }

    public string MonthlyThreshold { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the person's certificate can exempt them or add to the tax.
    /// </summary>
    public bool UsesElections { get; set; }

    /// <summary>
    /// Gets or sets each payer's own value: empty, an amount for each hour or the part of the employee's tax the payer pays.
    /// </summary>
    public string PayerValue { get; set; }

    public string YearlyMaximum { get; set; }
}

/// <summary>
/// A rule worked out by a country pack's withholding method: the method's tables and amounts, and how the person's
/// election and supplemental income are treated.
/// </summary>
public class IncomeTaxWithholdingViewModel
{
    public Dictionary<string, string> Tables { get; set; } = [];

    public Dictionary<string, string> Parameters { get; set; } = [];

    public bool UsesElections { get; set; }

    public string AllowanceAmount { get; set; }

    public string SupplementalRate { get; set; }

    public string SupplementalExcessRate { get; set; }

    public string SupplementalExcessThreshold { get; set; }

    /// <summary>
    /// Gets or sets the flat rates of kinds of supplemental income with their own, a kind and a percent on each line.
    /// </summary>
    public string SupplementalRates { get; set; }

    public string SupplementalBasis { get; set; }

    public string ResidentCredit { get; set; }

    public string DeductedTaxCodes { get; set; }

    [BindNever]
    public bool ShowDeductedTaxCodes { get; set; }

    public string CreditedTaxCodes { get; set; }

    [BindNever]
    public bool ShowCreditedTaxCodes { get; set; }

    [BindNever]
    public string MethodDisplayName { get; set; }

    [BindNever]
    public bool HandlesSupplementalIncome { get; set; }

    [BindNever]
    public IList<(string Key, string Label, bool Required)> TableInputs { get; set; } = [];

    [BindNever]
    public IList<(string Key, string Label, bool Required)> ParameterInputs { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> AvailableTables { get; set; } = [];
}
