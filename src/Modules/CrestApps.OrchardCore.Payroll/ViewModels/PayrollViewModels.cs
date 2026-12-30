using CrestApps.OrchardCore.Addresses.Core.Editing;
using CrestApps.OrchardCore.Payroll.Core.Canada;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Payroll.ViewModels;

/// <summary>
/// The employer editor's details and registrations.
/// </summary>
public class EmployerViewModel
{
    public string Name { get; set; }

    public string LegalName { get; set; }

    public string TaxId { get; set; }

    public string CountryPack { get; set; }

    public string Currency { get; set; }

    public string LogoPath { get; set; }

    public string SignatoryName { get; set; }

    public string SignatoryTitle { get; set; }

    public string ContactName { get; set; }

    public string ContactEmail { get; set; }

    public string ContactPhone { get; set; }

    public bool Active { get; set; } = true;

    [BindNever]
    public bool ShowStatus { get; set; }

    public IList<EmployerRegistrationRow> Registrations { get; set; } = [];

    public string[] WorkJurisdictions { get; set; } = [];

    /// <summary>
    /// Gets or sets the jurisdictions to choose from: the tax jurisdictions set up under Taxation, the ones the income
    /// tax rules use and any the employer already has.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> JurisdictionOptions { get; set; } = [];

    /// <summary>
    /// Gets or sets the deposit schedules to choose from.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> DepositOptions { get; set; } = [];

    /// <summary>
    /// Gets or sets the tax categories a registration can cover.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> CategoryOptions { get; set; } = [];

    /// <summary>
    /// Gets or sets the site's sales tax registrations, whose return can report the withholding too; empty when the site
    /// files no sales tax.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> CombinedReturnOptions { get; set; } = [];

    /// <summary>
    /// Gets or sets the rows of the assigned rates: one dated value of one tax each.
    /// </summary>
    public IList<EmployerTaxValueRow> TaxValueRows { get; set; } = [];

    /// <summary>
    /// Gets or sets the taxes the Assigned Rates card shows.
    /// </summary>
    [BindNever]
    public IList<EmployerTaxValueEditor> TaxEditors { get; set; } = [];

    /// <summary>
    /// Gets or sets the rows of the taxes calculated elsewhere.
    /// </summary>
    public IList<EmployerTaxExceptionRow> TaxExceptions { get; set; } = [];

    /// <summary>
    /// Gets or sets the tax codes to suggest for a tax calculated elsewhere.
    /// </summary>
    [BindNever]
    public IList<string> TaxCodeOptions { get; set; } = [];

    /// <summary>
    /// Gets or sets the rows of how many people the employer has.
    /// </summary>
    public IList<EmployerHeadcountRow> Headcounts { get; set; } = [];

    /// <summary>
    /// Gets or sets the rows of the approved private plans.
    /// </summary>
    public IList<EmployerPrivatePlanRow> PrivatePlans { get; set; } = [];

    /// <summary>
    /// Gets or sets the programs a private plan can replace: those the income tax rules name.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> ProgramOptions { get; set; } = [];
}

/// <summary>
/// A row of the employer's size: how many people in a jurisdiction from a pay date on.
/// </summary>
public class EmployerHeadcountRow
{
    public string Jurisdiction { get; set; }

    public int? Employees { get; set; }

    public DateOnly? From { get; set; }
}

/// <summary>
/// A row of the private plans.
/// </summary>
public class EmployerPrivatePlanRow
{
    public string Program { get; set; }

    public string Approval { get; set; }

    public DateOnly? From { get; set; }

    public DateOnly? To { get; set; }
}

/// <summary>
/// One row of the employer's size, as its partial draws it.
/// </summary>
/// <param name="Prefix">The model-binding name of the rows.</param>
/// <param name="Key">The row's key in the rows' Index field.</param>
/// <param name="Row">The row.</param>
/// <param name="Editor">The editor, for its choices.</param>
public sealed record EmployerHeadcountRowEditor(string Prefix, string Key, EmployerHeadcountRow Row, EmployerViewModel Editor);

/// <summary>
/// One row of the private plans, as its partial draws it.
/// </summary>
/// <param name="Prefix">The model-binding name of the rows.</param>
/// <param name="Key">The row's key in the rows' Index field.</param>
/// <param name="Row">The row.</param>
/// <param name="Editor">The editor, for its choices.</param>
public sealed record EmployerPrivatePlanRowEditor(string Prefix, string Key, EmployerPrivatePlanRow Row, EmployerViewModel Editor);

/// <summary>
/// A row of the taxes calculated elsewhere: a jurisdiction or one of its taxes until a day.
/// </summary>
public class EmployerTaxExceptionRow
{
    public string Jurisdiction { get; set; }

    public string TaxCode { get; set; }

    public string Reason { get; set; }

    public DateOnly? LastDay { get; set; }

    [BindNever]
    public string RecordedBy { get; set; }

    [BindNever]
    public DateTimeOffset? RecordedOn { get; set; }
}

/// <summary>
/// One row of the 'Taxes calculated elsewhere' card, as its partial draws it.
/// </summary>
/// <param name="Prefix">The model-binding name of the rows.</param>
/// <param name="Key">The row's key in the rows' Index field.</param>
/// <param name="Row">The row.</param>
/// <param name="Editor">The editor, for its choices.</param>
public sealed record EmployerTaxExceptionRowEditor(string Prefix, string Key, EmployerTaxExceptionRow Row, EmployerViewModel Editor);

/// <summary>
/// A row of the registrations: one registration.
/// </summary>
public class EmployerRegistrationRow
{
    public string Jurisdiction { get; set; }

    public string Agency { get; set; }

    public string AccountId { get; set; }

    public string DepositFrequency { get; set; }

    public string Categories { get; set; }

    public string CombinedReturnRegistrationId { get; set; }
}

/// <summary>
/// A row of the assigned rates: one tax's value from a day on.
/// </summary>
public class EmployerTaxValueRow
{
    public string TaxCode { get; set; }

    public string Rate { get; set; }

    public DateOnly? From { get; set; }
}

/// <summary>
/// A tax on the Assigned Rates card: an income tax rule that takes each payer's own value, or a code the employer has
/// values for that no rule takes one for any more.
/// </summary>
/// <param name="TaxCode">The tax code.</param>
/// <param name="Name">The rule's name, or the code.</param>
/// <param name="Kind">One of the payer value kinds, or <see langword="null"/> when no rule takes one.</param>
/// <param name="Default">The rule's own rate or multiplier, used without the employer's.</param>
/// <param name="Rows">The employer's values.</param>
/// <param name="NewEmployer">What the agency gives a new employer, only shown, or <see langword="null"/>.</param>
public sealed record EmployerTaxValueEditor(string TaxCode, string Name, string Kind, decimal? Default, IList<EmployerTaxValueRow> Rows, decimal? NewEmployer = null)
{
    /// <summary>
    /// Gets whether the value is an amount for each hour worked.
    /// </summary>
    public bool IsHourly
        => Kind == Taxation.Models.IncomeTaxPayerValueKinds.HourlyAmount;

    /// <summary>
    /// Gets whether the value is the percent of the employee's tax the employer pays.
    /// </summary>
    public bool IsPaidShare
        => Kind == Taxation.Models.IncomeTaxPayerValueKinds.PaidShare;

    /// <summary>
    /// Gets whether the value is a multiplier rather than a percent.
    /// </summary>
    public bool IsMultiplier
        => Kind == Taxation.Models.IncomeTaxPayerValueKinds.Multiplier;

    /// <summary>
    /// Gets whether no rule takes a value for the code, so pay runs don't use it.
    /// </summary>
    public bool IsUnused
        => Kind is null;
}

/// <summary>
/// One row of the Assigned Rates card, as its partial draws it.
/// </summary>
/// <param name="Prefix">The model-binding name of the rows.</param>
/// <param name="Key">The row's key in the rows' Index field.</param>
/// <param name="Row">The row.</param>
/// <param name="Tax">The tax the row is for.</param>
public sealed record EmployerTaxValueRowEditor(string Prefix, string Key, EmployerTaxValueRow Row, EmployerTaxValueEditor Tax);

/// <summary>
/// One row of the tax registrations editor, as its partial draws it.
/// </summary>
/// <param name="Prefix">The model-binding name of the rows.</param>
/// <param name="Key">The row's key in the rows' Index field.</param>
/// <param name="Row">The row.</param>
/// <param name="Editor">The editor, for its choices.</param>
public sealed record EmployerRegistrationRowEditor(string Prefix, string Key, EmployerRegistrationRow Row, EmployerViewModel Editor);

/// <summary>
/// The employer's address card.
/// </summary>
public class EmployerAddressViewModel
{
    public AddressEditorViewModel Address { get; set; } = new();

    [BindNever]
    public IShape AddressEditor { get; set; }
}

/// <summary>
/// The employer's funding account card, with Banking on.
/// </summary>
public class EmployerFundingViewModel
{
    public string FundingBankAccountId { get; set; }

    [BindNever]
    public IList<SelectListItem> Accounts { get; set; } = [];
}

/// <summary>
/// The employer's Canada card, with Canada Payroll Filings on.
/// </summary>
public class EmployerCanadaViewModel
{
    public int? DentalBenefitsCode { get; set; }

    public IList<CanadaLevyRow> Levies { get; set; } = [];

    [BindNever]
    public CanadaRemittanceRules Remittances { get; set; }

    public bool MovesToWorkingDay { get; set; }

    public string PublicHolidays { get; set; }

    public string QuarterlyUpTo { get; set; }

    public string MonthlyUpTo { get; set; }

    public string TwiceMonthlyUpTo { get; set; }

    [BindNever]
    public IList<SelectListItem> LevyTaxes { get; set; } = [];
}

/// <summary>
/// An employer's figures for a levy in a year, as typed on its Canada card.
/// </summary>
public class CanadaLevyRow
{
    public string TaxCode { get; set; }

    public int? Year { get; set; }

    public string Rate { get; set; }

    public string Exemption { get; set; }

    public string EstimatedPayroll { get; set; }

    public string Credit { get; set; }
}

/// <summary>
/// One row of the levies on the Canada card: what its fields are named and what it shows.
/// </summary>
/// <param name="Prefix">The name of the list.</param>
/// <param name="Key">The key of the row.</param>
/// <param name="Row">The figures.</param>
/// <param name="Taxes">The levies to choose from.</param>
public sealed record CanadaLevyRowEditor(string Prefix, string Key, CanadaLevyRow Row, IList<SelectListItem> Taxes);

/// <summary>
/// Payroll's card on a team.
/// </summary>
public class PayrollTeamViewModel
{
    public string LedgerCode { get; set; }

    public string Jurisdictions { get; set; }
}

/// <summary>
/// Payroll's settings.
/// </summary>
public class PayrollSettingsViewModel
{
    public bool AllowPreparerToApprove { get; set; }

    public bool AllowChangingOwnPay { get; set; }

    public bool EmployeeReview { get; set; }

    public string DefaultCountryPack { get; set; }

    public string DefaultCurrency { get; set; }

    public string TaxProvider { get; set; }

    public string MinimumNetPay { get; set; }

    public string MinimumHourlyWage { get; set; }

    public string MaximumTipCredit { get; set; }

    [BindNever]
    public IList<SelectListItem> TaxProviders { get; set; } = [];
}

/// <summary>
/// The employer list: the employers the user may manage, and whether they may add one.
/// </summary>
public class EmployersIndexViewModel
{
    [BindNever]
    public IReadOnlyList<Employer> Employers { get; set; } = [];

    [BindNever]
    public bool CanAdd { get; set; }

    [BindNever]
    public AdminListContext List { get; set; }
}

/// <summary>
/// A row of the pay profile list.
/// </summary>
public class PayProfileRow
{
    public EmployeePayProfile Profile { get; set; }

    public string StaffName { get; set; }

    public string EmployerName { get; set; }

    public string ScheduleName { get; set; }

    public IReadOnlyList<CrestApps.OrchardCore.Payroll.Services.PayBlocker> Blockers { get; set; } = [];
}

/// <summary>
/// The pay profile editor's main card.
/// </summary>
public class PayProfileViewModel
{
    public string StaffMemberId { get; set; }

    public string EmployerId { get; set; }

    public string PayScheduleId { get; set; }

    public string WorkerType { get; set; }

    public string OvertimeStatus { get; set; }

    public bool Tipped { get; set; }

    public bool BackupWithholding { get; set; }

    public bool WithholdFromFirstPayment { get; set; }

    public string UnemploymentJurisdiction { get; set; }

    public string[] ExemptPrograms { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> UnemploymentStates { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> Programs { get; set; } = [];

    public string Status { get; set; }

    public string LegalName { get; set; }

    public string WorkSiteTeamId { get; set; }

    public DateOnly? RetroPayFrom { get; set; }

    public string DepartmentTeamId { get; set; }

    public string ActivityCode { get; set; }

    public string Job { get; set; }

    public string TaxId { get; set; }

    public bool RemoveTaxId { get; set; }

    [BindNever]
    public bool IsNew { get; set; }

    [BindNever]
    public string StaffName { get; set; }

    [BindNever]
    public string TaxIdHint { get; set; }

    [BindNever]
    public bool CanRevealTaxId { get; set; }

    [BindNever]
    public string ProfileId { get; set; }

    [BindNever]
    public IList<string> SameTaxIdStaff { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> StaffMembers { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> Employers { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> Schedules { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> Teams { get; set; } = [];

    [BindNever]
    public IReadOnlyList<CrestApps.OrchardCore.Payroll.Services.PayBlocker> Blockers { get; set; } = [];
}

/// <summary>
/// An election of a pay profile's history.
/// </summary>
/// <param name="Election">The election.</param>
/// <param name="Text">What it says, in the words of its certificate.</param>
public sealed record PayProfileElectionRow(TaxElection Election, string Text);

/// <summary>
/// The pay profile's elections card: the history and a new election.
/// </summary>
public class PayProfileElectionsViewModel
{
    public string NewJurisdiction { get; set; }

    public DateOnly? NewEffectiveFrom { get; set; }

    public Dictionary<string, string> NewValues { get; set; } = new(StringComparer.Ordinal);

    [BindNever]
    public IList<PayProfileElectionRow> History { get; set; } = [];

    [BindNever]
    public IList<string> Jurisdictions { get; set; } = [];

    [BindNever]
    public IList<CrestApps.OrchardCore.Taxation.Services.ElectionField> Fields { get; set; } = [];

    /// <summary>
    /// Gets or sets every certificate, for the page to show the fields of the jurisdiction chosen.
    /// </summary>
    [BindNever]
    public IList<CrestApps.OrchardCore.Taxation.Services.ElectionFieldSet> FieldSets { get; set; } = [];

    /// <summary>
    /// Gets or sets the claims to be exempt that ended, or end this year: the jurisdiction and the last day.
    /// </summary>
    [BindNever]
    public IList<(string Jurisdiction, DateOnly LastDay, bool Ended)> EndingExemptions { get; set; } = [];
}

/// <summary>
/// The fields of a certificate, as their partial draws them.
/// </summary>
/// <param name="Prefix">The model-binding name of the values.</param>
/// <param name="Fields">The fields.</param>
/// <param name="Values">The typed values.</param>
public sealed record PayProfileElectionFieldsEditor(string Prefix, IEnumerable<CrestApps.OrchardCore.Taxation.Services.ElectionField> Fields, IDictionary<string, string> Values);

/// <summary>
/// The pay profile's net pay card.
/// </summary>
public class PayProfileDistributionViewModel
{
    public IList<NetPayRowViewModel> Rows { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> BankAccounts { get; set; } = [];
}

/// <summary>
/// A row of the net pay split, as typed.
/// </summary>
public class NetPayRowViewModel
{
    public string Method { get; set; }

    public string BankAccountId { get; set; }

    public string Split { get; set; }

    public string Value { get; set; }
}

/// <summary>
/// The pay profile's home address card.
/// </summary>
public class PayProfileAddressViewModel
{
    public AddressEditorViewModel Address { get; set; } = new();

    /// <summary>
    /// Gets or sets the first day at the address, when the person moved; empty to correct the address on file.
    /// </summary>
    public DateOnly? MovedOn { get; set; }

    /// <summary>
    /// Gets or sets the moves to forget, by their first day.
    /// </summary>
    public string[] RemovedResidences { get; set; } = [];

    /// <summary>
    /// Gets or sets where the person lived, the latest first.
    /// </summary>
    [BindNever]
    public IList<PayrollResidence> Residences { get; set; } = [];

    [BindNever]
    public IShape AddressEditor { get; set; }
}

/// <summary>
/// The pay item list of a profile.
/// </summary>
public class PayItemsIndexViewModel
{
    [BindNever]
    public EmployeePayProfile Profile { get; set; }

    [BindNever]
    public string StaffName { get; set; }

    [BindNever]
    public string EmployerName { get; set; }

    [BindNever]
    public IReadOnlyList<EmployeePayItem> Items { get; set; } = [];

    [BindNever]
    public IReadOnlyDictionary<string, PayCode> Codes { get; set; } = new Dictionary<string, PayCode>();

    [BindNever]
    public bool CanManage { get; set; }

    [BindNever]
    public AdminListContext List { get; set; }
}

/// <summary>
/// The pay item editor.
/// </summary>
public class PayItemViewModel
{
    public string PayCodeId { get; set; }

    public string Amount { get; set; }

    public string Percent { get; set; }

    public DateOnly? StartDate { get; set; }

    public DateOnly? EndDate { get; set; }

    public string EmployerMatchPercent { get; set; }

    public string EmployerMatchLimitPercent { get; set; }

    public string Goal { get; set; }

    public string PeriodMaximum { get; set; }

    public string YearMaximum { get; set; }

    public string Note { get; set; }

    [BindNever]
    public string PaidTowardGoal { get; set; }

    [BindNever]
    public string ArrearsBalance { get; set; }

    [BindNever]
    public IList<SelectListItem> Codes { get; set; } = [];
}

/// <summary>
/// The Payroll card on a staff member's profile.
/// </summary>
public class StaffPayrollCardViewModel
{
    [BindNever]
    public string StaffMemberId { get; set; }

    [BindNever]
    public IReadOnlyList<PayProfileRow> Profiles { get; set; } = [];

    [BindNever]
    public bool CanAdd { get; set; }

    public bool ShowEmployer { get; set; }
}

/// <summary>
/// The page that shows a full tax id once.
/// </summary>
public class PayProfileTaxIdViewModel
{
    [BindNever]
    public string ProfileId { get; set; }

    [BindNever]
    public string StaffName { get; set; }

    [BindNever]
    public string TaxId { get; set; }
}

/// <summary>
/// The Payroll card of the pay code editor.
/// </summary>
public class PayrollPayCodeViewModel
{
    public string Calculation { get; set; }

    public string[] BaseCodeIds { get; set; } = [];

    public Dictionary<string, string> Treatments { get; set; } = new(StringComparer.Ordinal);

    public bool Supplemental { get; set; }

    public bool CountsInRegularRate { get; set; }

    public bool CountsAsHoursWorked { get; set; }

    public string PeriodLimit { get; set; }

    public IList<DatedAmountViewModel> YearLimits { get; set; } = [];

    public string LifetimeLimit { get; set; }

    public int Priority { get; set; }

    public string Arrears { get; set; }

    public string Proration { get; set; }

    public bool InRetroPay { get; set; }

    public string[] FormBoxes { get; set; } = [];

    public IList<PayCodeStateTreatmentViewModel> StateTreatments { get; set; } = [];

    [BindNever]
    public IReadOnlyList<PayCodeStateTreatment> ShippedStateTreatments { get; set; } = [];

    [BindNever]
    public string ClassDefault { get; set; }

    [BindNever]
    public IList<SelectListItem> Categories { get; set; } = [];

    public string CategoryName(string category)
        => Categories.FirstOrDefault(item => item.Value == category)?.Text ?? category;

    [BindNever]
    public IList<SelectListItem> BaseCodes { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> FormBoxOptions { get; set; } = [];
}

/// <summary>
/// A state that counts a pay code differently for a tax.
/// </summary>
public class PayCodeStateTreatmentViewModel
{
    public string Jurisdiction { get; set; }

    public string Category { get; set; }

    public string Treatment { get; set; }
}

/// <summary>
/// A row of dated amounts, such as a yearly limit.
/// </summary>
public class DatedAmountViewModel
{
    public DateOnly? EffectiveFrom { get; set; }

    public string Amount { get; set; }
}

/// <summary>
/// What a pay profile would be paid for the current period.
/// </summary>
public class PayPreviewViewModel
{
    public string ProfileId { get; set; }

    public string StaffName { get; set; }

    public DateOnly PeriodStart { get; set; }

    public DateOnly PeriodEnd { get; set; }

    public DateOnly PayDate { get; set; }

    public string Currency { get; set; }

    public IList<PayPreviewLine> Lines { get; set; } = [];

    public decimal Gross { get; set; }

    public decimal Net { get; set; }

    public IList<PayStatementPayment> Payments { get; set; } = [];

    public List<string> Warnings { get; set; } = [];

    /// <summary>
    /// Gets what would stop this pay in a pay run.
    /// </summary>
    public List<CrestApps.OrchardCore.Payroll.Services.PayBlocker> Blockers { get; } = [];

    public bool MissingSchedule { get; set; }
}

/// <summary>
/// A line of a pay preview.
/// </summary>
/// <param name="Line">The line.</param>
/// <param name="Code">The pay code's code, or <see langword="null"/> for a tax.</param>
public sealed record PayPreviewLine(PayStatementLine Line, string Code);

/// <summary>
/// The pay run list.
/// </summary>
public class PayRunsIndexViewModel
{
    public string EmployerId { get; set; }

    [BindNever]
    public bool CanAdd { get; set; }

    [BindNever]
    public AdminListContext List { get; set; }
}

/// <summary>
/// The editor of a new pay run.
/// </summary>
public class PayRunViewModel
{
    public string Title { get; set; }

    public string PayScheduleId { get; set; }

    /// <summary>Gets or sets who is paid: <c>Schedule</c> (everyone on the pay schedule) or <c>People</c>.</summary>
    public string Paid { get; set; }

    public string[] StaffMemberIds { get; set; } = [];

    public string Type { get; set; }

    public DateOnly? PeriodStart { get; set; }

    public DateOnly? PeriodEnd { get; set; }

    public DateOnly? PayDate { get; set; }

    public string SupplementalMethod { get; set; }

    [BindNever]
    public IList<SelectListItem> Schedules { get; set; } = [];
}

/// <summary>
/// The employer filter of a payroll page (pay runs, liabilities, filings, year end). Built with
/// <c>IDisplayManager&lt;PayrollEmployerFilter&gt;</c>: the company's own payroll renders nothing, and Multiple
/// Employers adds the employer picker, so a page names its employer only when there is more than one.
/// </summary>
public sealed class PayrollEmployerFilter
{
    /// <summary>Gets or sets the employer shown.</summary>
    public string EmployerId { get; set; }

    /// <summary>Gets or sets the employers the user may choose.</summary>
    public IList<SelectListItem> Employers { get; set; } = [];

    /// <summary>Gets or sets the id of the form the picker submits, or <see langword="null"/> for the one it is in.</summary>
    public string FormId { get; set; }
}

/// <summary>
/// The display types of <see cref="PayrollEmployerFilter"/>.
/// </summary>
public static class PayrollEmployerFilterDisplayTypes
{
    /// <summary>A small picker in an admin list's toolbar that submits its form when changed.</summary>
    public const string Toolbar = "Toolbar";

    /// <summary>A labeled picker among the other fields of a page's filter form.</summary>
    public const string Field = "Field";

    /// <summary>A filter card of its own, for a page whose only filter is the employer.</summary>
    public const string Card = "Card";
}

/// <summary>
/// The employer of a pay run, a pay profile or a payroll page's filter, chosen with Multiple Employers on.
/// </summary>
public class PayrollEmployerViewModel
{
    public string EmployerId { get; set; }

    [BindNever]
    public IList<SelectListItem> Employers { get; set; } = [];

    [BindNever]
    public string Hint { get; set; }
}

/// <summary>
/// An input typed on a pay run's page.
/// </summary>
public class PayRunInputViewModel
{
    public string StaffMemberId { get; set; }

    public string PayCodeId { get; set; }

    public string Hours { get; set; }

    public string Amount { get; set; }

    public string Rate { get; set; }

    public DateOnly? Date { get; set; }

    public string Note { get; set; }

    public bool IsNet { get; set; }

    public DateOnly? EarnedFrom { get; set; }

    public DateOnly? EarnedTo { get; set; }
}

/// <summary>
/// A pay run's page.
/// </summary>
public class PayRunDetailsViewModel
{
    [BindNever]
    public PayRun Run { get; set; }

    [BindNever]
    public string EmployerName { get; set; }

    [BindNever]
    public string ScheduleName { get; set; }

    [BindNever]
    public string Currency { get; set; }

    [BindNever]
    public IList<(PayRunInput Input, string StaffName, string Code)> Inputs { get; set; } = [];

    [BindNever]
    public IList<(PayRunIssue Issue, string StaffName)> Issues { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> StaffOptions { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> CodeOptions { get; set; } = [];

    [BindNever]
    public bool CanPrepare { get; set; }

    [BindNever]
    public string ApprovalStatus { get; set; }

    [BindNever]
    public string ApprovalUrl { get; set; }

    [BindNever]
    public bool CanDecide { get; set; }

    [BindNever]
    public string DecideRefusal { get; set; }

    /// <summary>Gets or sets a value indicating whether the user may process the run.</summary>
    public bool CanProcess { get; set; }

    [BindNever]
    public AdminListContext Statements { get; set; }

    /// <summary>
    /// Gets or sets the open questions of employees about their pay: their name and note.
    /// </summary>
    public IList<(string StaffName, string Note)> Questions { get; set; } = [];

    public PayRunInputViewModel NewInput { get; set; } = new();
}

/// <summary>
/// A pay statement's page.
/// </summary>
public class PayStatementViewModel
{
    [BindNever]
    public PayStatement Statement { get; set; }

    [BindNever]
    public PayRun Run { get; set; }

    [BindNever]
    public IDictionary<string, string> Codes { get; set; } = new Dictionary<string, string>();

    /// <summary>Gets or sets a value indicating whether the user may void the statement and reissue its payments.</summary>
    public bool CanVoid { get; set; }

    /// <summary>Gets or sets the number of the statement this one reverses, or of the one that reversed it.</summary>
    public string LinkedNumber { get; set; }
}

/// <summary>
/// My Pay: the person's statements and pay profiles.
/// </summary>
public class MyPayIndexViewModel
{
    /// <summary>Gets or sets a value indicating whether the signed-in user is a staff member.</summary>
    public bool IsStaff { get; set; }

    /// <summary>Gets or sets a value indicating whether the person may change their elections and net pay split.</summary>
    public bool CanManageDetails { get; set; }

    /// <summary>Gets or sets a value indicating whether the person may manage their own bank accounts in Banking.</summary>
    public bool CanManageBankAccounts { get; set; }

    [BindNever]
    public AdminListContext Statements { get; set; }

    [BindNever]
    public IList<(EmployeePayProfile Profile, string EmployerName)> Profiles { get; set; } = [];

    [BindNever]
    public AdminListContext TaxForms { get; set; }

    [BindNever]
    public bool HasTaxForms { get; set; }

    /// <summary>
    /// Gets or sets the person's coming pay to review: the draft statement and its employer.
    /// </summary>
    public IList<(PayStatement Statement, string EmployerName)> ToReview { get; set; } = [];

    /// <summary>Gets or sets the coming pay to review, as a list.</summary>
    public AdminListContext ComingPay { get; set; }

    /// <summary>Gets or sets the employers that pay the person, as a list.</summary>
    public AdminListContext PayDetails { get; set; }
}

/// <summary>
/// A row of My Pay's statements.
/// </summary>
public class MyPayReviewViewModel
{
    public PayStatementViewModel Statement { get; set; }

    public string EmployerName { get; set; }

    public PayStatementReview Review { get; set; }

    public bool IsCurrent { get; set; }

    public string Note { get; set; }
}

/// <summary>
/// A statement of My Pay's coming pay, to review before the run is submitted.
/// </summary>
public sealed class MyPayComingPayRow
{
    /// <summary>Gets or sets the draft statement.</summary>
    public PayStatement Statement { get; set; }

    /// <summary>Gets or sets the name of the employer that pays it.</summary>
    public string EmployerName { get; set; }
}

/// <summary>
/// A pay profile of My Pay: one employer that pays the person.
/// </summary>
public sealed class MyPayProfileRow
{
    /// <summary>Gets or sets the profile.</summary>
    public EmployeePayProfile Profile { get; set; }

    /// <summary>Gets or sets the employer's name.</summary>
    public string EmployerName { get; set; }

    /// <summary>Gets or sets whether the person may change their elections and net pay split.</summary>
    public bool CanManageDetails { get; set; }
}

public sealed class MyPayStatementRow
{
    /// <summary>Gets or sets the statement.</summary>
    public PayStatement Statement { get; set; }

    /// <summary>Gets or sets the name of the employer that paid it.</summary>
    public string EmployerName { get; set; }
}

/// <summary>
/// My Pay: the person's tax elections and net pay split with one employer.
/// </summary>
public class MyPayDetailsViewModel
{
    [BindNever]
    public string EmployerName { get; set; }

    [BindNever]
    public IShape Editor { get; set; }
}
