using CrestApps.Core.Models;
using CrestApps.OrchardCore.SensitiveData;

namespace CrestApps.OrchardCore.Banking.BankDebits.Models;

/// <summary>
/// A check that someone controls a bank account: two small deposits whose amounts they report. The amounts are protected
/// and never shown.
/// </summary>
public sealed class BankAccountCheck : CatalogItem
{
    /// <summary>
    /// Gets or sets the account.
    /// </summary>
    public string BankAccountId { get; set; }

    /// <summary>
    /// Gets or sets the version of the account's numbers the deposits check, in ticks of the time they were entered.
    /// </summary>
    public long NumberVersion { get; set; }

    /// <summary>
    /// Gets or sets the bank and the last digits, which count the checks of one number whoever adds it.
    /// </summary>
    public string AccountKey { get; set; }

    /// <summary>
    /// Gets or sets the amounts in cents, protected.
    /// </summary>
    public IList<ProtectedValue> Amounts { get; set; } = [];

    /// <summary>
    /// Gets or sets the disbursements that carry the deposits.
    /// </summary>
    public IList<string> DisbursementIds { get; set; } = [];

    /// <summary>
    /// Gets or sets the disbursements that were written to a bank file.
    /// </summary>
    public IList<string> SentIds { get; set; } = [];

    /// <summary>
    /// Gets or sets where it stands.
    /// </summary>
    public BankAccountCheckStatus Status { get; set; }

    /// <summary>
    /// Gets or sets how often the amounts were reported.
    /// </summary>
    public int Tries { get; set; }

    /// <summary>
    /// Gets or sets how often they may be.
    /// </summary>
    public int MaxTries { get; set; }

    /// <summary>
    /// Gets or sets when it started, in UTC.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when both deposits were written to a bank file, in UTC.
    /// </summary>
    public DateTime? SentUtc { get; set; }

    /// <summary>
    /// Gets or sets when the time to report the amounts ends, in UTC.
    /// </summary>
    public DateTime? ExpiresUtc { get; set; }

    /// <summary>
    /// Gets or sets when it ended, in UTC.
    /// </summary>
    public DateTime? ClosedUtc { get; set; }
}
