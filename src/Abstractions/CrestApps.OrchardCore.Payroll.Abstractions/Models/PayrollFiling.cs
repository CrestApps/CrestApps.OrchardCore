using System.Text.Json.Serialization;
using CrestApps.Core;
using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Payroll.Models;

/// <summary>
/// A deposit of payroll taxes the business made to an agency for a liability period, recorded so the liabilities show
/// what is left to pay. Payroll never moves the money: the business deposits and records it here.
/// </summary>
public sealed class TaxDeposit : CatalogItem, IModifiedUtcAwareModel
{
    /// <summary>Gets or sets the employer.</summary>
    public string EmployerId { get; set; }

    /// <summary>Gets or sets the jurisdiction deposited to, such as US.</summary>
    public string Jurisdiction { get; set; }

    /// <summary>Gets or sets the group of taxes (<see cref="TaxLiabilityGroups"/>).</summary>
    public string Group { get; set; } = TaxLiabilityGroups.Withholding;

    /// <summary>
    /// Gets or sets the code of the agency (<see cref="TaxAgency.Code"/>) when its taxes are a liability of their own, or
    /// <see langword="null"/>.
    /// </summary>
    public string Agency { get; set; }

    /// <summary>Gets or sets the first day of the liability period paid.</summary>
    public DateOnly PeriodStart { get; set; }

    /// <summary>Gets or sets the last day of the liability period paid.</summary>
    public DateOnly PeriodEnd { get; set; }

    /// <summary>Gets or sets the amount deposited.</summary>
    public decimal Amount { get; set; }

    /// <summary>Gets or sets the day it was deposited.</summary>
    public DateOnly PaidOn { get; set; }

    /// <summary>Gets or sets the agency's confirmation number.</summary>
    public string Reference { get; set; }

    /// <summary>Gets or sets who recorded it.</summary>
    public string RecordedBy { get; set; }

    /// <summary>Gets or sets when it was recorded.</summary>
    public DateTime CreatedUtc { get; set; }

    /// <inheritdoc />
    public DateTime? ModifiedUtc { get; set; }
}

/// <summary>
/// The groups payroll taxes are deposited in: the taxes withheld and matched (income tax, social insurance), and
/// unemployment taxes, which most countries collect apart.
/// </summary>
public static class TaxLiabilityGroups
{
    /// <summary>Income tax withheld and social insurance of both sides.</summary>
    public const string Withholding = "Withholding";

    /// <summary>Unemployment taxes.</summary>
    public const string Unemployment = "Unemployment";

    /// <summary>
    /// Taxes withheld from payments that are not wages, such as backup withholding on a contractor's payments: deposited
    /// and filed apart from the payroll taxes (Form 945 in the United States).
    /// </summary>
    public const string NonPayrollWithholding = "NonPayrollWithholding";

    /// <summary>
    /// The country's income tax and social insurance of farm workers, deposited and filed apart from those of other
    /// employees (Form 943 in the United States).
    /// </summary>
    public const string FarmWithholding = "FarmWithholding";
}

/// <summary>
/// How often an employer deposits a jurisdiction's withholding, stored as text on its registration.
/// </summary>
public static class DepositSchedules
{
    /// <summary>By the 15th of the next month.</summary>
    public const string Monthly = "Monthly";

    /// <summary>Pay dates Wednesday to Friday by the next Wednesday; Saturday to Tuesday by the next Friday.</summary>
    public const string SemiWeekly = "SemiWeekly";

    /// <summary>By the last day of the month after the quarter.</summary>
    public const string Quarterly = "Quarterly";

    /// <summary>By the last day of January of the next year.</summary>
    public const string Annual = "Annual";

    /// <summary>
    /// Every quarter, by the 15th of the month after it (a Canadian quarterly remitter).
    /// </summary>
    public const string QuarterlyMidMonth = "QuarterlyMidMonth";

    /// <summary>
    /// Twice a month: the 1st to the 15th by the 25th, the 16th to the month's end by the 10th of the next month (a
    /// Canadian accelerated remitter, threshold 1).
    /// </summary>
    public const string TwiceMonthly = "TwiceMonthly";

    /// <summary>
    /// Four times a month: the 1st to the 7th, the 8th to the 14th, the 15th to the 21st and the 22nd to the month's
    /// end, each by the third working day after it (a Canadian accelerated remitter, threshold 2).
    /// </summary>
    public const string FourTimesMonthly = "FourTimesMonthly";

    /// <summary>
    /// Every week, by the Wednesday after it (such as Connecticut's weekly remitters).
    /// </summary>
    public const string Weekly = "Weekly";

    /// <summary>
    /// Every month, by the 20th day after it (such as Indiana's early monthly filers).
    /// </summary>
    public const string EarlyMonthly = "EarlyMonthly";

    /// <summary>
    /// Eight times a month, within three working days (Delaware).
    /// </summary>
    public const string EighthMonthly = "EighthMonthly";

    /// <summary>
    /// Within three working days after the payroll that brings the taxes to the agency's amount.
    /// </summary>
    public const string WithinThreeDays = "WithinThreeDays";

    /// <summary>
    /// Within five working days after the payroll that brings the taxes to the agency's amount.
    /// </summary>
    public const string WithinFiveDays = "WithinFiveDays";

    /// <summary>
    /// With each federal deposit of the employer.
    /// </summary>
    public const string Federal = "Federal";
}

/// <summary>
/// A period of payroll taxes owed to a jurisdiction: what the statements with pay dates in it owe (both sides), what
/// was deposited, what is left and when it is due. Derived from the statements and the deposits; never stored.
/// </summary>
public sealed class TaxLiabilityPeriod
{
    /// <summary>Gets or sets the employer.</summary>
    public string EmployerId { get; set; }

    /// <summary>Gets or sets the jurisdiction.</summary>
    public string Jurisdiction { get; set; }

    /// <summary>Gets or sets the group of taxes.</summary>
    public string Group { get; set; }

    /// <summary>
    /// Gets or sets the code of the agency (<see cref="TaxAgency.Code"/>) when its taxes are a liability of their own, or
    /// <see langword="null"/> for the jurisdiction's own agency.
    /// </summary>
    public string Agency { get; set; }

    /// <summary>Gets or sets the agency's name, or <see langword="null"/> when none is known.</summary>
    public string AgencyName { get; set; }

    /// <summary>Gets or sets the deposit schedule the period follows.</summary>
    public string Schedule { get; set; }

    /// <summary>Gets or sets the first day.</summary>
    public DateOnly PeriodStart { get; set; }

    /// <summary>Gets or sets the last day.</summary>
    public DateOnly PeriodEnd { get; set; }

    /// <summary>
    /// Gets or sets the day the deposit is due. Meaningless when <see cref="Reason"/> is
    /// <see cref="TaxDueReason.NoDueDate"/>.
    /// </summary>
    public DateOnly DueDate { get; set; }

    /// <summary>Gets or sets why the deposit is due that day when it isn't the schedule's ordinary day.</summary>
    public TaxDueReason Reason { get; set; }

    /// <summary>Gets or sets the currency.</summary>
    public string Currency { get; set; }

    /// <summary>Gets or sets what the employees' taxes withheld add.</summary>
    public decimal EmployeeTaxes { get; set; }

    /// <summary>Gets or sets what the employer's taxes add.</summary>
    public decimal EmployerTaxes { get; set; }

    /// <summary>Gets or sets what was deposited.</summary>
    public decimal Deposited { get; set; }

    /// <summary>Gets the amount owed.</summary>
    public decimal Owed
        => EmployeeTaxes + EmployerTaxes;

    /// <summary>Gets what is left to deposit (below zero when more was deposited).</summary>
    public decimal Balance
        => Owed - Deposited;

    /// <summary>Gets a stable key of the period.</summary>
    public string Key
        => string.IsNullOrEmpty(Agency)
            ? $"{EmployerId}:{Jurisdiction}:{Group}:{PeriodStart:yyyyMMdd}"
            : $"{EmployerId}:{Jurisdiction}:{Group}:{Agency}:{PeriodStart:yyyyMMdd}";
}

/// <summary>
/// Why a deposit is due on its day.
/// </summary>
public enum TaxDueReason
{
    /// <summary>
    /// The deposit schedule says so.
    /// </summary>
    Schedule,

    /// <summary>
    /// The taxes of the period came to the agency's next-day amount.
    /// </summary>
    NextDay,

    /// <summary>
    /// The taxes are small enough to be paid with the return.
    /// </summary>
    WithReturn,

    /// <summary>
    /// The taxes are small enough to be carried to a later quarter.
    /// </summary>
    Carried,

    /// <summary>
    /// No date is known: the payee bills them, or says when.
    /// </summary>
    NoDueDate,
}

/// <summary>
/// The totals of a tax form for a period, prepared from the final statements: a quarterly or annual return, or the
/// year's wage statements of each person with their transmittal. Filed by the business; amended by a new filing that
/// names the one it corrects.
/// </summary>
public sealed class PayrollFiling : CatalogItem, IModifiedUtcAwareModel
{
    /// <summary>Gets or sets the employer.</summary>
    public string EmployerId { get; set; }

    /// <summary>Gets or sets the form's stored name, such as US-941.</summary>
    public string Form { get; set; }

    /// <summary>Gets or sets the year.</summary>
    public int Year { get; set; }

    /// <summary>Gets or sets the quarter, 1 to 4, of a quarterly form, or 0.</summary>
    public int Quarter { get; set; }

    /// <summary>Gets or sets the status.</summary>
    public PayrollFilingStatus Status { get; set; }

    /// <summary>Gets or sets the form's boxes, by their number, such as "2" or "5a".</summary>
    public Dictionary<string, decimal> Boxes { get; set; } = new(StringComparer.Ordinal);

    /// <summary>Gets or sets each person's statement of a form that has one per person, such as a wage statement.</summary>
    public IList<PayrollFilingPerson> People { get; set; } = [];

    /// <summary>Gets or sets the notes the form found, such as a person with no tax id.</summary>
    public IList<string> Notes { get; set; } = [];

    /// <summary>
    /// Gets or sets the form's values that are set anew each year and had none for the filing's year, so an earlier
    /// year's was used: the filing is marked as filed only once a person confirms them.
    /// </summary>
    public IList<PayrollFilingOldValue> OldValues { get; set; } = [];

    /// <summary>Gets or sets the tables that go with the form, such as Form 940's Schedule A.</summary>
    public IList<PayrollFilingSchedule> Schedules { get; set; } = [];

    /// <summary>
    /// Gets or sets the amounts a person typed on the draft in place of what the form worked out: they are kept when the
    /// draft is prepared again, and an amendment starts with them.
    /// </summary>
    public IList<PayrollFilingCorrection> Corrections { get; set; } = [];

    /// <summary>Gets or sets who prepared it last.</summary>
    public string PreparedBy { get; set; }

    /// <summary>Gets or sets when it was prepared last.</summary>
    public DateTime? PreparedUtc { get; set; }

    /// <summary>Gets or sets the day it was filed.</summary>
    public DateOnly? FiledOn { get; set; }

    /// <summary>Gets or sets the agency's confirmation number.</summary>
    public string Reference { get; set; }

    /// <summary>Gets or sets the filing this one corrects, or <see langword="null"/>.</summary>
    public string AmendsId { get; set; }

    /// <summary>Gets or sets when it was added.</summary>
    public DateTime CreatedUtc { get; set; }

    /// <inheritdoc />
    public DateTime? ModifiedUtc { get; set; }

    /// <summary>Gets the period's name, such as 2026 Q4 or 2026.</summary>
    public string Period
        => Quarter > 0 ? $"{Year} Q{Quarter}" : $"{Year}";
}

/// <summary>
/// A yearly value of a form that a filing took from an earlier year.
/// </summary>
/// <param name="Name">The value's name, such as MaximumPensionableEarnings.</param>
/// <param name="Year">The year it was set for.</param>
/// <param name="Amount">The value.</param>
public sealed record PayrollFilingOldValue(string Name, int Year, decimal Amount);

/// <summary>
/// An amount a person typed on a draft filing in place of what the form worked out, with who did and why.
/// </summary>
public sealed class PayrollFilingCorrection
{
    /// <summary>Gets or sets the pay profile of the person whose statement it is on, or <see langword="null"/> for the filing.</summary>
    public string ProfileId { get; set; }

    /// <summary>Gets or sets the jurisdiction of the statement, for a form with a statement per jurisdiction.</summary>
    public string Jurisdiction { get; set; }

    /// <summary>Gets or sets the box or line.</summary>
    public string Box { get; set; }

    /// <summary>Gets or sets the amount.</summary>
    public decimal Amount { get; set; }

    /// <summary>Gets or sets why it was typed.</summary>
    public string Reason { get; set; }

    /// <summary>Gets or sets who typed it.</summary>
    public string EnteredBy { get; set; }

    /// <summary>Gets or sets when it was typed.</summary>
    public DateTime EnteredUtc { get; set; }
}

/// <summary>
/// The status of a filing.
/// </summary>
public enum PayrollFilingStatus
{
    /// <summary>Prepared and open to preparing again.</summary>
    Draft,

    /// <summary>Filed by the business; never changed again.</summary>
    Filed,

    /// <summary>Filed, then corrected by a later filing.</summary>
    Amended,
}

/// <summary>
/// One person's statement of a filing, such as a wage statement: the boxes and the names as printed. The tax id is
/// never stored here; it is read from the pay profile when a file needs it.
/// </summary>
public sealed class PayrollFilingPerson
{
    /// <summary>Gets or sets the staff member.</summary>
    public string StaffMemberId { get; set; }

    /// <summary>Gets or sets the pay profile.</summary>
    public string ProfileId { get; set; }

    /// <summary>Gets or sets the name as printed.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets the address lines as printed.</summary>
    public IList<string> Address { get; set; } = [];

    /// <summary>Gets or sets the last characters of the tax id, as printed.</summary>
    public string TaxIdHint { get; set; }

    /// <summary>
    /// Gets or sets the jurisdiction the statement is for, when a person has one statement per jurisdiction, such as a
    /// T4 slip per province of employment (its box 10): stored when the filing is prepared, as statements said it then.
    /// </summary>
    public string Jurisdiction { get; set; }

    /// <summary>Gets or sets the boxes.</summary>
    public Dictionary<string, decimal> Boxes { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets the boxes that hold a text, such as the occupation codes of a W-2's box 14b, by number.
    /// </summary>
    public Dictionary<string, string> Codes { get; set; } = new(StringComparer.Ordinal);

    /// <summary>Gets or sets the numbers of the boxes a person should look at, because a check of the form failed.</summary>
    public IList<string> ToCheck { get; set; } = [];

    /// <summary>
    /// Gets or sets the amounts of each jurisdiction below the country on the statement, such as a W-2's state and local
    /// boxes (15 to 20): stored when the filing is prepared.
    /// </summary>
    public IList<PayrollFilingJurisdictionAmount> JurisdictionAmounts { get; set; } = [];
}

/// <summary>
/// The wages and the income tax of one jurisdiction below the country on a person's statement, such as a state's or a
/// city's (a W-2's boxes 15 to 17 or 18 to 20).
/// </summary>
public sealed class PayrollFilingJurisdictionAmount
{
    /// <summary>Gets or sets the jurisdiction, such as US-MI or US-MI-DETROIT.</summary>
    public string Jurisdiction { get; set; }

    /// <summary>
    /// Gets or sets the code of the place within a jurisdiction that has many, such as 0203 for an Ohio school district,
    /// or <see langword="null"/>.
    /// </summary>
    public string LocalCode { get; set; }

    /// <summary>Gets or sets the name printed for a local jurisdiction, such as DETROIT (a W-2's box 20).</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets the employer's account id with the jurisdiction, from its registration (a W-2's box 15).</summary>
    public string AccountId { get; set; }

    /// <summary>Gets or sets the wages the jurisdiction's income tax was worked out on.</summary>
    public decimal Wages { get; set; }

    /// <summary>Gets or sets the income tax withheld for the jurisdiction.</summary>
    public decimal Tax { get; set; }

    /// <summary>
    /// Gets or sets every tax the person paid the state, the income tax among them, for a state's file that asks for
    /// more than the income tax; <see langword="null"/> on a filing prepared before they were kept, and on a local one.
    /// </summary>
    public IList<PayrollFilingTaxAmount> Taxes { get; set; }

    /// <summary>
    /// Gets a value indicating whether the jurisdiction is local (a county, a city, a school district): it has a region
    /// and more, such as US-MI-DETROIT.
    /// </summary>
    [JsonIgnore]
    public bool IsLocal
        => Jurisdiction?.Count(character => character == '-') >= 2;

    /// <summary>Gets the jurisdiction of the country and region, such as US-MI for US-MI-DETROIT.</summary>
    [JsonIgnore]
    public string Region
        => Jurisdiction?.Split('-') is { Length: >= 2 } parts ? $"{parts[0]}-{parts[1]}" : Jurisdiction;
}

/// <summary>
/// A tax a person paid in a filing's period.
/// </summary>
public sealed class PayrollFilingTaxAmount
{
    /// <summary>Gets or sets the tax's code, such as US-OR-STT.</summary>
    public string TaxCode { get; set; }

    /// <summary>Gets or sets the wages the tax is on.</summary>
    public decimal Wages { get; set; }

    /// <summary>Gets or sets the tax.</summary>
    public decimal Tax { get; set; }
}
