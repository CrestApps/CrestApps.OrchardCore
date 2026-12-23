using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Banking.BankDebits.Models;

/// <summary>
/// Asks to collect money from a bank account.
/// </summary>
public sealed class BankDebitRequest
{
    /// <summary>
    /// Gets or sets the key that makes asking twice give the same debit: the payment attempt, never a new value per try.
    /// </summary>
    public string IdempotencyKey { get; set; }

    /// <summary>
    /// Gets or sets who owes the money.
    /// </summary>
    public PartyRef Payer { get; set; }

    /// <summary>
    /// Gets or sets the payer's name.
    /// </summary>
    public string PayerName { get; set; }

    /// <summary>
    /// Gets or sets the parties whose bank accounts and authorizations this payer may pay with, themselves included. An
    /// account of anyone else is refused. Only the payer when it is empty.
    /// </summary>
    public IReadOnlyList<PartyRef> AccountOwners { get; set; } = [];

    /// <summary>
    /// Gets or sets the amount.
    /// </summary>
    public decimal Amount { get; set; }

    /// <summary>
    /// Gets or sets the currency.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets the bank account.
    /// </summary>
    public string BankAccountId { get; set; }

    /// <summary>
    /// Gets or sets the reference the payment authorization names the account by.
    /// </summary>
    public string MethodReference { get; set; }

    /// <summary>
    /// Gets or sets the record the debit pays.
    /// </summary>
    public RecordRef Source { get; set; }

    /// <summary>
    /// Gets or sets the records an authorization can name to cover the debit, the most exact one first.
    /// <see cref="Source"/> alone when it is empty.
    /// </summary>
    public IReadOnlyList<RecordRef> CoveredBy { get; set; } = [];

    /// <summary>
    /// Gets or sets what the debit pays, in words.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets the short reference for the payer's bank statement.
    /// </summary>
    public string StatementReference { get; set; }

    /// <summary>
    /// Gets or sets the user name of who asks for it, or <see langword="null"/> for the site itself.
    /// </summary>
    public string CreatedBy { get; set; }
}
