namespace CrestApps.OrchardCore.Ach.Models;

/// <summary>
/// The batch header record (type 5): the company, the class of the entries and their effective date.
/// </summary>
public sealed class AchBatchHeader
{
    /// <summary>
    /// Gets or sets the service class code (<see cref="AchServiceClassCodes"/>).
    /// </summary>
    public string ServiceClassCode { get; set; }

    /// <summary>
    /// Gets or sets the company name.
    /// </summary>
    public string CompanyName { get; set; }

    /// <summary>
    /// Gets or sets the company's discretionary data.
    /// </summary>
    public string CompanyDiscretionaryData { get; set; }

    /// <summary>
    /// Gets or sets the company identification.
    /// </summary>
    public string CompanyIdentification { get; set; }

    /// <summary>
    /// Gets or sets the Standard Entry Class code (<see cref="AchSecCodes"/>).
    /// </summary>
    public string SecCode { get; set; }

    /// <summary>
    /// Gets or sets the description of the entries.
    /// </summary>
    public string CompanyEntryDescription { get; set; }

    /// <summary>
    /// Gets or sets the company descriptive date.
    /// </summary>
    public string CompanyDescriptiveDate { get; set; }

    /// <summary>
    /// Gets or sets the date the entries should settle, or <see langword="null"/> when the file does not give a date.
    /// </summary>
    public DateOnly? EffectiveDate { get; set; }

    /// <summary>
    /// Gets or sets the settlement day of the year the ACH operator writes, three digits; empty in a file the
    /// originator sends.
    /// </summary>
    public string SettlementDate { get; set; }

    /// <summary>
    /// Gets or sets the originator status code, 1 for an originator that is not a government agency.
    /// </summary>
    public string OriginatorStatusCode { get; set; } = "1";

    /// <summary>
    /// Gets or sets the eight digits of the originating bank.
    /// </summary>
    public string OriginatingDfi { get; set; }

    /// <summary>
    /// Gets or sets the number of the batch in the file, from 1.
    /// </summary>
    public int BatchNumber { get; set; }
}
