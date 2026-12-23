using System.Text.Json.Serialization;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Banking.BankDebits.Models;

/// <summary>
/// Money to collect once from a bank account, for one record, on the account holder's authorization. It holds no account
/// number: only the account it names does, protected.
/// </summary>
public sealed class BankDebit : CatalogItem
{
    /// <summary>
    /// Gets or sets who owes the money.
    /// </summary>
    public PartyRef Payer { get; set; }

    /// <summary>
    /// Gets or sets the payer's name, for pages and the bank file.
    /// </summary>
    public string PayerName { get; set; }

    /// <summary>
    /// Gets or sets the amount.
    /// </summary>
    public decimal Amount { get; set; }

    /// <summary>
    /// Gets or sets the currency.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets the bank account the money comes from.
    /// </summary>
    public string BankAccountId { get; set; }

    /// <summary>
    /// Gets or sets the last digits of the account's number, for pages.
    /// </summary>
    public string AccountLastFour { get; set; }

    /// <summary>
    /// Gets or sets the name of the account's holder, which the bank file names.
    /// </summary>
    public string AccountHolder { get; set; }

    /// <summary>
    /// Gets or sets the reference the payment authorization names the account by.
    /// </summary>
    public string MethodReference { get; set; }

    /// <summary>
    /// Gets or sets the payment authorization the debit is made on.
    /// </summary>
    public string AuthorizationId { get; set; }

    /// <summary>
    /// Gets or sets who gave the authorization: the payer, or another holder of the account.
    /// </summary>
    public PartyRef AuthorizationPayer { get; set; }

    /// <summary>
    /// Gets or sets the record the debit pays. One record has at most one open debit.
    /// </summary>
    public RecordRef Source { get; set; }

    /// <summary>
    /// Gets or sets the records an authorization can name to cover the debit, the most exact one first.
    /// </summary>
    public IList<RecordRef> CoveredBy { get; set; } = [];

    /// <summary>
    /// Gets or sets what the debit pays, in words, such as an invoice number.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the short reference the payer sees on the bank statement, such as an invoice number. The bank file
    /// holds its first 15 characters.
    /// </summary>
    public string StatementReference { get; set; }

    /// <summary>
    /// Gets or sets the key that makes asking twice give the same debit.
    /// </summary>
    public string IdempotencyKey { get; set; }

    /// <summary>
    /// Gets or sets the provider that collects it.
    /// </summary>
    public string Provider { get; set; }

    /// <summary>
    /// Gets or sets the ACH originator that presented it. A debit is presented again only by the same one.
    /// </summary>
    public string OriginatorId { get; set; }

    /// <summary>
    /// Gets or sets the ACH standard entry class.
    /// </summary>
    public string SecCode { get; set; }

    /// <summary>
    /// Gets or sets whether the authorization allows one debit only.
    /// </summary>
    public bool IsSingle { get; set; }

    /// <summary>
    /// Gets or sets where it stands.
    /// </summary>
    public BankDebitStatus Status { get; set; }

    /// <summary>
    /// Gets or sets the times it was or will be presented to the bank, the current one last.
    /// </summary>
    public IList<BankDebitPresentment> Presentments { get; set; } = [];

    /// <summary>
    /// Gets or sets the first day the money may move, when it is presented again.
    /// </summary>
    public DateOnly? NotBefore { get; set; }

    /// <summary>
    /// Gets or sets why it was last left out of a bank file, or <see langword="null"/>. It is cleared when the debit goes in
    /// a file or ends.
    /// </summary>
    public string WaitingReason { get; set; }

    /// <summary>
    /// Gets or sets when it was made, in UTC.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets the user name of who asked for it, or <see langword="null"/> for the site itself.
    /// </summary>
    public string CreatedBy { get; set; }

    /// <summary>
    /// Gets or sets when the clearing time passed, in UTC. It stays when the bank returns the debit later.
    /// </summary>
    public DateTime? ClearedUtc { get; set; }

    /// <summary>
    /// Gets or sets when it ended without the money, in UTC.
    /// </summary>
    public DateTime? EndedUtc { get; set; }

    /// <summary>
    /// Gets or sets the bank's last return code.
    /// </summary>
    public string ReturnCode { get; set; }

    /// <summary>
    /// Gets or sets why it ended without the money.
    /// </summary>
    public BankDebitFailure Failure { get; set; }

    /// <summary>
    /// Gets or sets the reason in words.
    /// </summary>
    public string FailureReason { get; set; }

    /// <summary>
    /// Gets or sets whether a person must look at it.
    /// </summary>
    public bool NeedsReview { get; set; }

    /// <summary>
    /// Gets or sets why a person must look at it, or what they did about it.
    /// </summary>
    public string ReviewNote { get; set; }

    /// <summary>
    /// Gets or sets who recorded that they dealt with it.
    /// </summary>
    public string ReviewedBy { get; set; }

    /// <summary>
    /// Gets or sets when that was, in UTC.
    /// </summary>
    public DateTime? ReviewedUtc { get; set; }

    /// <summary>
    /// Gets the current presentment.
    /// </summary>
    [JsonIgnore]
    public BankDebitPresentment Current
        => Presentments.Count > 0 ? Presentments[^1] : null;

    /// <summary>
    /// Gets whether the debit can still take the money: neither paid nor ended.
    /// </summary>
    [JsonIgnore]
    public bool IsOpen
        => Status is BankDebitStatus.Created or BankDebitStatus.Batched or BankDebitStatus.Transmitted or BankDebitStatus.Settling;
}
