using CrestApps.OrchardCore.Parties.Models;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Models;

/// <summary>
/// Asks a payer for an authorization.
/// </summary>
public sealed class PaymentAuthorizationCreate
{
    /// <summary>
    /// Gets or sets who pays.
    /// </summary>
    public PartyRef Payer { get; set; }

    /// <summary>
    /// Gets or sets the payer's name for the text, or <see langword="null"/> to read it from the payer.
    /// </summary>
    public string PayerName { get; set; }

    /// <summary>
    /// Gets or sets the key of the payment rail.
    /// </summary>
    public string Rail { get; set; }

    /// <summary>
    /// Gets or sets the reference of the saved payment method. Never an account or card number.
    /// </summary>
    public string MethodReference { get; set; }

    /// <summary>
    /// Gets or sets how the method is shown.
    /// </summary>
    public string MethodLabel { get; set; }

    /// <summary>
    /// Gets or sets the last digits of the method, at most four.
    /// </summary>
    public string Last4 { get; set; }

    /// <summary>
    /// Gets or sets what the payer is asked to allow.
    /// </summary>
    public PaymentAuthorizationScope Scope { get; set; } = new();

    /// <summary>
    /// Gets or sets whether a business or a consumer owns the bank account. The bank debit rail needs it.
    /// </summary>
    public BankAccountHolderType? HolderType { get; set; }

    /// <summary>
    /// Gets or sets the standard entry class code of a bank debit, or <see langword="null"/> for <c>CCD</c> when a
    /// business owns the account and <c>WEB</c> when a consumer does.
    /// </summary>
    public string StandardEntryClass { get; set; }

    /// <summary>
    /// Gets or sets the full name of the person who signs.
    /// </summary>
    public string SignerName { get; set; }

    /// <summary>
    /// Gets or sets the e-mail address of the person who signs.
    /// </summary>
    public string SignerEmail { get; set; }

    /// <summary>
    /// Gets or sets the user who signs, when they have an account. Then nobody else who is signed in can sign.
    /// </summary>
    public string SignerUserId { get; set; }

    /// <summary>
    /// Gets or sets a note shown above the text on the signing page.
    /// </summary>
    public string Message { get; set; }

    /// <summary>
    /// Gets or sets whether the signing link is e-mailed to <see cref="SignerEmail"/>.
    /// </summary>
    public bool SendEmail { get; set; }

    /// <summary>
    /// Gets or sets the user who asks.
    /// </summary>
    public string RequestedByUserId { get; set; }

    /// <summary>
    /// Gets or sets the name of who asks.
    /// </summary>
    public string RequestedByName { get; set; }

    /// <summary>
    /// Gets or sets a callback that keeps the caller's own data on the authorization with <c>Put</c>, before the text is
    /// written and anything is saved. It must not change the payer, the method or the scope.
    /// </summary>
    public Action<PaymentAuthorization> Initialize { get; set; }
}
