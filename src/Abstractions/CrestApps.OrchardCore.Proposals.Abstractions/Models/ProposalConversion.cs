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
    /// The agreement it made.
    /// </summary>
    public string AgreementId { get; set; }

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
    /// When the observers were told.
    /// </summary>
    public DateTime? AnnouncedUtc { get; set; }

    /// <summary>
    /// Whether nothing is left to do.
    /// </summary>
    public bool IsDone()
        => ConvertedUtc is not null && AnnouncedUtc is not null;
}
