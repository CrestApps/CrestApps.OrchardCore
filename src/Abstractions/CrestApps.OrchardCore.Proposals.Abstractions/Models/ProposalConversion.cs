namespace CrestApps.OrchardCore.Proposals.Models;

/// <summary>
/// How far a signed proposal is with becoming its agreement and invoice, kept on the estimate.
/// </summary>
public sealed class ProposalConversion
{
    /// <summary>
    /// When the conversion was asked for the first time, which is when the proposal was signed.
    /// </summary>
    public DateTime RequestedUtc { get; set; }

    /// <summary>
    /// When it is tried next.
    /// </summary>
    public DateTime NextAttemptUtc { get; set; }

    /// <summary>
    /// How often it was tried and couldn't be finished.
    /// </summary>
    public int Attempts { get; set; }

    /// <summary>
    /// Why the last try didn't finish.
    /// </summary>
    public string Error { get; set; }

    /// <summary>
    /// Whether it only waits for the client to sign the other document.
    /// </summary>
    public bool WaitsForClient { get; set; }

    /// <summary>
    /// When it saved the renewal, before the proposal is accepted. A renewal that is gone after that isn't made again.
    /// </summary>
    public DateTime? RenewedUtc { get; set; }

    /// <summary>
    /// The agreement it made.
    /// </summary>
    public string AgreementId { get; set; }

    /// <summary>
    /// Why the billing of the agreement didn't start, when someone deleted, suspended or canceled the agreement before it could.
    /// </summary>
    public string AgreementProblem { get; set; }

    /// <summary>
    /// The first invoice it made.
    /// </summary>
    public string InvoiceId { get; set; }

    /// <summary>
    /// Why the first invoice was left as a draft although the proposal said to issue it.
    /// </summary>
    public string InvoiceProblem { get; set; }

    /// <summary>
    /// When everything was made.
    /// </summary>
    public DateTime? ConvertedUtc { get; set; }

    /// <summary>
    /// When it was closed without an agreement: someone decided that nothing is made of what the client signed.
    /// </summary>
    public DateTime? ClosedUtc { get; set; }

    /// <summary>
    /// Why it was closed, as the client is told.
    /// </summary>
    public string ClosedReason { get; set; }

    /// <summary>
    /// The user who closed it.
    /// </summary>
    public string ClosedByUserId { get; set; }

    /// <summary>
    /// When the client was told that it was closed. Empty when no e-mail could be sent.
    /// </summary>
    public DateTime? ClientToldUtc { get; set; }

    /// <summary>
    /// When the observers were told, or everything about its closing was done.
    /// </summary>
    public DateTime? AnnouncedUtc { get; set; }

    /// <summary>
    /// Whether nothing is left to do.
    /// </summary>
    public bool IsDone()
        => (ConvertedUtc is not null || ClosedUtc is not null) && AnnouncedUtc is not null;
}
