using CrestApps.Core;
using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Models;

/// <summary>
/// What a business's bank gave it to send ACH files from one of its own accounts: who the files say they come from and
/// go to, and the limits the business keeps to. An account has one profile that is on.
/// </summary>
public sealed class AchOriginatorProfile : CatalogItem, INameAwareModel, IModifiedUtcAwareModel
{
    /// <summary>
    /// The share of debits returned as unauthorized, in percent, above which the report warns.
    /// </summary>
    public const decimal DefaultUnauthorizedReturnRateLimit = 0.5m;

    /// <summary>
    /// The share of debits returned for administrative reasons, in percent, above which the report warns.
    /// </summary>
    public const decimal DefaultAdministrativeReturnRateLimit = 3m;

    /// <summary>
    /// The share of debits returned for any reason, in percent, above which the report warns.
    /// </summary>
    public const decimal DefaultOverallReturnRateLimit = 15m;

    /// <summary>
    /// Gets or sets the profile's name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether files are sent with the profile.
    /// </summary>
    public bool IsEnabled { get; set; } = true;

    /// <summary>
    /// Gets or sets the business's own bank account the files move money from or to.
    /// </summary>
    public string BankAccountId { get; set; }

    /// <summary>
    /// Gets or sets the routing number of the bank that originates the entries (the ODFI); empty for the account's own
    /// bank. Trace numbers start with its first eight digits.
    /// </summary>
    public string OriginatingRoutingNumber { get; set; }

    /// <summary>
    /// Gets or sets the routing number of the bank that receives the file; empty for the account's own bank.
    /// </summary>
    public string ImmediateDestination { get; set; }

    /// <summary>
    /// Gets or sets the name of the bank that receives the file.
    /// </summary>
    public string ImmediateDestinationName { get; set; }

    /// <summary>
    /// Gets or sets the origin the bank gave the business, ten characters at most, often its tax id with a leading 1.
    /// </summary>
    public string ImmediateOrigin { get; set; }

    /// <summary>
    /// Gets or sets the origin's name.
    /// </summary>
    public string ImmediateOriginName { get; set; }

    /// <summary>
    /// Gets or sets the company name the payee's bank statement shows, sixteen characters at most.
    /// </summary>
    public string CompanyName { get; set; }

    /// <summary>
    /// Gets or sets the company identification the bank gave the business, ten characters at most.
    /// </summary>
    public string CompanyIdentification { get; set; }

    /// <summary>
    /// Gets or sets the company discretionary data, twenty characters at most, when the bank asks for it.
    /// </summary>
    public string CompanyDiscretionaryData { get; set; }

    /// <summary>
    /// Gets or sets the description of the entries when their batch has none, ten characters at most, such as PAYROLL.
    /// </summary>
    public string CompanyEntryDescription { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether each batch ends with an entry on the business's account for its total (an
    /// offset entry), which some banks ask for.
    /// </summary>
    public bool IncludeOffset { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether entries may settle the day their file is made. Off unless the bank agreed
    /// to it: same-day entries cost more and have their own deadlines and limit.
    /// </summary>
    public bool AllowSameDay { get; set; }

    /// <summary>
    /// Gets or sets how the files go to the bank: the name of an <c>IAchFileTransport</c>, or empty to download each
    /// file and send it by hand.
    /// </summary>
    public string TransportName { get; set; }

    /// <summary>
    /// Gets or sets the most money one file may send out, or <see langword="null"/> for no limit.
    /// </summary>
    public decimal? MaxFileCredits { get; set; }

    /// <summary>
    /// Gets or sets the most money the files of a day may send out, or <see langword="null"/> for no limit.
    /// </summary>
    public decimal? MaxDayCredits { get; set; }

    /// <summary>
    /// Gets or sets the most money one file may collect, or <see langword="null"/> for no limit.
    /// </summary>
    public decimal? MaxFileDebits { get; set; }

    /// <summary>
    /// Gets or sets the most money the files of a day may collect, or <see langword="null"/> for no limit.
    /// </summary>
    public decimal? MaxDayDebits { get; set; }

    /// <summary>
    /// Gets or sets the share of debits returned as unauthorized, in percent, above which the report warns.
    /// </summary>
    public decimal UnauthorizedReturnRateLimit { get; set; } = DefaultUnauthorizedReturnRateLimit;

    /// <summary>
    /// Gets or sets the share of debits returned for administrative reasons, in percent, above which the report warns.
    /// </summary>
    public decimal AdministrativeReturnRateLimit { get; set; } = DefaultAdministrativeReturnRateLimit;

    /// <summary>
    /// Gets or sets the share of debits returned for any reason, in percent, above which the report warns.
    /// </summary>
    public decimal OverallReturnRateLimit { get; set; } = DefaultOverallReturnRateLimit;

    /// <summary>
    /// Gets or sets when the profile was added.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when the profile last changed.
    /// </summary>
    public DateTime? ModifiedUtc { get; set; }
}
