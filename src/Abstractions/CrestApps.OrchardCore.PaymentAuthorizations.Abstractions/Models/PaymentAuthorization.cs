using CrestApps.Core.Models;
using CrestApps.OrchardCore.Parties.Models;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Models;

/// <summary>
/// A payer's permission to charge one saved payment method within a scope. It keeps the exact text the payer signed;
/// changing a template never changes it. It never holds a bank account or card number: only a reference to the saved
/// method and at most its last four digits.
/// </summary>
/// <remarks>
/// Change it through <see cref="Services.IPaymentAuthorizationService"/> only. A module keeps its own data on it with
/// <c>Put</c>, such as <see cref="BankDebitAuthorizationDetails"/>.
/// </remarks>
public sealed class PaymentAuthorization : CatalogItem
{
    /// <summary>
    /// Gets or sets who pays.
    /// </summary>
    public PartyRef Payer { get; set; }

    /// <summary>
    /// Gets or sets the payer's name when the authorization was requested.
    /// </summary>
    public string PayerName { get; set; }

    /// <summary>
    /// Gets or sets the key of the payment rail.
    /// </summary>
    public string Rail { get; set; }

    /// <summary>
    /// Gets or sets the reference of the saved payment method. Only the module that saved the method can read it; it is
    /// never an account or card number.
    /// </summary>
    public string MethodReference { get; set; }

    /// <summary>
    /// Gets or sets how the method is shown, such as "Checking account at Contoso Bank".
    /// </summary>
    public string MethodLabel { get; set; }

    /// <summary>
    /// Gets or sets the last digits of the method, at most four.
    /// </summary>
    public string Last4 { get; set; }

    /// <summary>
    /// Gets or sets what the payer allowed.
    /// </summary>
    public PaymentAuthorizationScope Scope { get; set; } = new();

    /// <summary>
    /// Gets or sets the title of the text.
    /// </summary>
    public string TextTitle { get; set; }

    /// <summary>
    /// Gets or sets the text the payer reads and signs, exactly as shown.
    /// </summary>
    public string Text { get; set; }

    /// <summary>
    /// Gets or sets the version of the template the text was written from.
    /// </summary>
    public string TextVersion { get; set; }

    /// <summary>
    /// Gets or sets the SHA-256 of <see cref="Text"/>, in lower-case hexadecimal.
    /// </summary>
    public string TextSha256 { get; set; }

    /// <summary>
    /// Gets or sets the signature request that holds the evidence.
    /// </summary>
    public string SignatureRequestId { get; set; }

    /// <summary>
    /// Gets or sets the full name of the person who signs.
    /// </summary>
    public string SignerName { get; set; }

    /// <summary>
    /// Gets or sets the e-mail address of the person who signs.
    /// </summary>
    public string SignerEmail { get; set; }

    /// <summary>
    /// Gets or sets the user who signs, when they have an account.
    /// </summary>
    public string SignerUserId { get; set; }

    /// <summary>
    /// Gets or sets the stored state. Read <see cref="GetStatus"/> to know whether it ended by itself.
    /// </summary>
    public PaymentAuthorizationStatus Status { get; set; }

    /// <summary>
    /// Gets or sets when it was requested, in UTC.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets the user who requested it.
    /// </summary>
    public string RequestedByUserId { get; set; }

    /// <summary>
    /// Gets or sets who was shown the signing link besides the signer, the first one first.
    /// </summary>
    public IList<PaymentAuthorizationLinkView> LinkViews { get; set; } = [];

    /// <summary>
    /// Gets or sets when the payer signed, in UTC.
    /// </summary>
    public DateTime? GrantedUtc { get; set; }

    /// <summary>
    /// Gets or sets when it was revoked, expired or cancelled, in UTC.
    /// </summary>
    public DateTime? EndedUtc { get; set; }

    /// <summary>
    /// Gets or sets the user who revoked or withdrew it.
    /// </summary>
    public string RevokedByUserId { get; set; }

    /// <summary>
    /// Gets or sets whether the payer revoked it themselves.
    /// </summary>
    public bool RevokedByPayer { get; set; }

    /// <summary>
    /// Gets or sets why it was revoked, declined or withdrawn.
    /// </summary>
    public string EndReason { get; set; }

    /// <summary>
    /// Gets or sets until when the authorization and its evidence are kept, in UTC. Empty while it waits or is active.
    /// </summary>
    public DateTime? RetainUntilUtc { get; set; }

    /// <summary>
    /// Gets or sets a number that every reservation of a charge, and every one given back, raises. It changes the stored
    /// document each time, so two reservations at once can't both be saved.
    /// </summary>
    public long UsesVersion { get; set; }

    /// <summary>
    /// Gets the state on a day: an active authorization past its last day is expired, before anything writes it down.
    /// </summary>
    /// <param name="today">The day, in the site's time zone.</param>
    /// <returns>The state.</returns>
    public PaymentAuthorizationStatus GetStatus(DateOnly today)
        => Status == PaymentAuthorizationStatus.Active && Scope?.EndDate < today
            ? PaymentAuthorizationStatus.Expired
            : Status;
}
