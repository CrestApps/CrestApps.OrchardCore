using CrestApps.Core;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Core.Canada;

/// <summary>
/// A Record of Employment (ROE): what an employee was paid and worked, pay period by pay period, when their pay stops.
/// Service Canada decides on Employment Insurance with it. A draft can be prepared again; an issued one is kept and is
/// corrected by another that amends it.
/// </summary>
public sealed class RecordOfEmployment : CatalogItem, IModifiedUtcAwareModel
{
    /// <summary>Gets or sets the employer.</summary>
    public string EmployerId { get; set; }

    /// <summary>Gets or sets the pay profile.</summary>
    public string ProfileId { get; set; }

    /// <summary>Gets or sets the staff member.</summary>
    public string StaffMemberId { get; set; }

    /// <summary>Gets or sets the status.</summary>
    public RecordOfEmploymentStatus Status { get; set; }

    /// <summary>Gets or sets the serial number Service Canada gave the issued record.</summary>
    public string SerialNumber { get; set; }

    /// <summary>Gets or sets the serial number of the record this one amends (block 2).</summary>
    public string AmendsSerialNumber { get; set; }

    /// <summary>Gets or sets how often the person is paid (block 6).</summary>
    public PayFrequency Frequency { get; set; }

    /// <summary>Gets or sets the first day worked (block 10).</summary>
    public DateOnly FirstDayWorked { get; set; }

    /// <summary>Gets or sets the last day the person was paid for (block 11).</summary>
    public DateOnly LastDayPaid { get; set; }

    /// <summary>Gets or sets the last day of the pay period of the last day paid (block 12).</summary>
    public DateOnly FinalPeriodEnd { get; set; }

    /// <summary>Gets or sets the occupation (block 13).</summary>
    public string Occupation { get; set; }

    /// <summary>Gets or sets whether the person is expected back (block 14).</summary>
    public RecordOfEmploymentRecall Recall { get; set; }

    /// <summary>Gets or sets the day the person is expected back (block 14).</summary>
    public DateOnly? RecallDate { get; set; }

    /// <summary>
    /// Gets or sets how many of the latest pay periods the total insurable hours count (block 15A), from Service Canada's
    /// guide for the pay period type; <see langword="null"/> for every one.
    /// </summary>
    public int? HoursPeriods { get; set; }

    /// <summary>
    /// Gets or sets how many of the latest pay periods the total insurable earnings count (block 15B); <see langword="null"/>
    /// for every one.
    /// </summary>
    public int? EarningsPeriods { get; set; }

    /// <summary>Gets or sets the pay periods, the last one first (block 15C).</summary>
    public IList<RecordOfEmploymentPeriod> Periods { get; set; } = [];

    /// <summary>Gets or sets the code of the reason for issuing the record (block 16), such as A00.</summary>
    public string ReasonCode { get; set; }

    /// <summary>
    /// Gets or sets vacation pay paid because the person left (block 17A). It is also in the earnings of the final period.
    /// </summary>
    public decimal VacationPay { get; set; }

    /// <summary>Gets or sets other money paid because the person left, such as severance (block 17C).</summary>
    public decimal OtherMoney { get; set; }

    /// <summary>Gets or sets comments, for what the other blocks can't say (block 18).</summary>
    public string Comments { get; set; }

    /// <summary>Gets or sets whether the record is in French (block 20).</summary>
    public bool French { get; set; }

    /// <summary>Gets or sets what to check before the record is sent.</summary>
    public IList<string> Notes { get; set; } = [];

    /// <summary>Gets or sets who prepared it.</summary>
    public string PreparedBy { get; set; }

    /// <summary>Gets or sets the day it was issued.</summary>
    public DateOnly? IssuedOn { get; set; }

    /// <summary>Gets or sets when it was created.</summary>
    public DateTime CreatedUtc { get; set; }

    /// <inheritdoc />
    public DateTime? ModifiedUtc { get; set; }

    /// <summary>
    /// Gets the total insurable hours (block 15A).
    /// </summary>
    public decimal TotalHours
        => Latest(HoursPeriods).Sum(period => period.Hours);

    /// <summary>
    /// Gets the total insurable earnings (block 15B).
    /// </summary>
    public decimal TotalEarnings
        => Latest(EarningsPeriods).Sum(period => period.Earnings);

    private IEnumerable<RecordOfEmploymentPeriod> Latest(int? count)
        => count is { } latest ? (Periods ?? []).Take(latest) : Periods ?? [];
}

/// <summary>
/// The insurable hours and earnings of one pay period of a record of employment.
/// </summary>
public sealed class RecordOfEmploymentPeriod
{
    /// <summary>Gets or sets the first day.</summary>
    public DateOnly Start { get; set; }

    /// <summary>Gets or sets the last day.</summary>
    public DateOnly End { get; set; }

    /// <summary>Gets or sets the insurable hours.</summary>
    public decimal Hours { get; set; }

    /// <summary>Gets or sets the insurable earnings.</summary>
    public decimal Earnings { get; set; }
}

/// <summary>
/// The status of a record of employment.
/// </summary>
public enum RecordOfEmploymentStatus
{
    /// <summary>Being prepared; it can still change.</summary>
    Draft,

    /// <summary>Sent to Service Canada; it is kept as it was sent.</summary>
    Issued,
}

/// <summary>
/// Whether the person of a record of employment is expected back.
/// </summary>
public enum RecordOfEmploymentRecall
{
    /// <summary>Nobody knows yet.</summary>
    Unknown,

    /// <summary>The person isn't coming back.</summary>
    NotReturning,

    /// <summary>The person is expected on a day.</summary>
    Date,
}
