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
    /// guide for the pay period type; <see langword="null"/> for the number of the guide (<see cref="MostPeriods"/>).
    /// </summary>
    public int? HoursPeriods { get; set; }

    /// <summary>
    /// Gets or sets how many of the latest pay periods the total insurable earnings count (block 15B); <see langword="null"/>
    /// for the number of Service Canada's guide for the pay period type.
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
        => (Periods ?? []).Take(HoursPeriods ?? MostPeriods(Frequency)).Sum(period => period.Hours);

    /// <summary>
    /// Gets the total insurable earnings (block 15B).
    /// </summary>
    public decimal TotalEarnings
        => (Periods ?? []).Take(EarningsPeriods ?? MostEarningsPeriods(Frequency)).Sum(period => period.Earnings);

    /// <summary>
    /// Gets how many of the latest pay periods a record holds and its insurable hours count (blocks 15A and 15C), by how
    /// often the person is paid: Service Canada's guide, "How to complete the record of employment form".
    /// </summary>
    /// <param name="frequency">How often the person is paid.</param>
    /// <returns>The number of pay periods.</returns>
    public static int MostPeriods(PayFrequency frequency)
        => frequency switch
        {
            PayFrequency.Weekly => 53,
            PayFrequency.Biweekly => 27,
            PayFrequency.SemiMonthly => 25,
            PayFrequency.Monthly => 13,
            PayFrequency.FourWeekly => 14,
            _ => int.MaxValue,
        };

    /// <summary>
    /// Gets how many of the latest pay periods the insurable earnings count (block 15B), by how often the person is paid.
    /// </summary>
    /// <param name="frequency">How often the person is paid.</param>
    /// <returns>The number of pay periods.</returns>
    public static int MostEarningsPeriods(PayFrequency frequency)
        => frequency switch
        {
            PayFrequency.Weekly => 27,
            PayFrequency.Biweekly => 14,
            PayFrequency.SemiMonthly => 13,
            PayFrequency.Monthly => 7,
            PayFrequency.FourWeekly => 7,
            _ => int.MaxValue,
        };
}
