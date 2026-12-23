using System.Globalization;

namespace CrestApps.OrchardCore.Ach.Models;

/// <summary>
/// One batch of a Nacha file: entries of one Standard Entry Class, company and effective date.
/// </summary>
public sealed class AchBatchRequest
{
    /// <summary>
    /// Gets or sets the Standard Entry Class of the batch (<see cref="AchSecCodes"/>).
    /// </summary>
    public string SecCode { get; set; } = AchSecCodes.Ppd;

    /// <summary>
    /// Gets or sets the service class code the batch must use (<see cref="AchServiceClassCodes"/>), or
    /// <see langword="null"/> for the one its entries call for: 200 for credits and debits, 220 for credits only and
    /// 225 for debits only. A code that does not allow the batch's entries is refused.
    /// </summary>
    public string ServiceClassCode { get; set; }

    /// <summary>
    /// Gets or sets the company name the receiver's bank statement shows, sixteen characters at most.
    /// </summary>
    public string CompanyName { get; set; }

    /// <summary>
    /// Gets or sets the company's discretionary data, twenty characters at most; usually empty.
    /// </summary>
    public string CompanyDiscretionaryData { get; set; }

    /// <summary>
    /// Gets or sets the company identification the bank gave the originator, ten characters at most.
    /// </summary>
    public string CompanyIdentification { get; set; }

    /// <summary>
    /// Gets or sets the description of the entries the receiver sees, ten characters at most, such as PAYROLL.
    /// </summary>
    public string CompanyEntryDescription { get; set; }

    /// <summary>
    /// Gets or sets the date the receiver sees with the description, six characters at most, such as <c>NOV 26</c>,
    /// or the same-day settlement window from <see cref="SameDayDescriptiveDate(TimeOnly)"/>; usually empty.
    /// </summary>
    public string CompanyDescriptiveDate { get; set; }

    /// <summary>
    /// Gets or sets the date the entries should settle.
    /// </summary>
    public DateOnly EffectiveDate { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the batch is sent for same-day settlement: its effective date must be
    /// the day the file is made, and no entry may be over <see cref="AchFormat.SameDayEntryLimitCents"/>.
    /// </summary>
    public bool IsSameDay { get; set; }

    /// <summary>
    /// Gets or sets the eight digits of the originating bank (<see cref="AchTraceNumbers.OriginatingDfiOf(string)"/>).
    /// </summary>
    public string OriginatingDfi { get; set; }

    /// <summary>
    /// Gets or sets the entries.
    /// </summary>
    public IList<AchEntryRequest> Entries { get; set; } = [];

    /// <summary>
    /// Gets or sets the originator's account that balances the batch with one offset entry, which some banks ask for,
    /// or <see langword="null"/> for none. The offset debits the account for the credits over the debits, or credits
    /// it for the debits over the credits, and is left out when the batch nets to zero.
    /// </summary>
    public AchOffsetRequest Offset { get; set; }

    /// <summary>
    /// Returns the company descriptive date that tells the originating bank a batch is meant for same-day settlement
    /// in a window: <c>SD</c> and the window's time, such as <c>SD1300</c>.
    /// </summary>
    /// <param name="settlementWindow">The time of the window.</param>
    /// <returns>The six characters.</returns>
    public static string SameDayDescriptiveDate(TimeOnly settlementWindow)
        => "SD" + settlementWindow.ToString("HHmm", CultureInfo.InvariantCulture);
}
