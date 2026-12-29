using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Signatures.Models;

namespace CrestApps.OrchardCore.Invoicing.Services;

/// <summary>
/// Stores and finds estimates. Drafts change through the catalog; a sent estimate changes only through
/// <see cref="IEstimateCommandService"/>, and a change to its offer makes a revision.
/// </summary>
public interface IEstimateManager : ICatalogManager<Estimate>
{
    /// <summary>
    /// Returns a page of estimates, newest first.
    /// </summary>
    Task<PageResult<Estimate>> PageAsync(int page, int pageSize, EstimateQuery query, CancellationToken cancellationToken = default);
}

/// <summary>
/// The filters of a list of estimates.
/// </summary>
public sealed class EstimateQuery
{
    /// <summary>
    /// Gets or sets text matched against the number, the customer's name and the reference.
    /// </summary>
    public string Search { get; set; }

    /// <summary>
    /// Gets or sets the status to show.
    /// </summary>
    public EstimateStatus? Status { get; set; }

    /// <summary>
    /// Gets or sets the parties billed, when only theirs are shown.
    /// </summary>
    public IList<PartyRef> BillTo { get; set; } = [];

    /// <summary>
    /// Gets or sets the opportunity whose quotes are shown, when only its are.
    /// </summary>
    public string OpportunityId { get; set; }
}

/// <summary>
/// The commands that move an estimate on: send it, record the customer's answer, revise, cancel or expire it, and turn
/// it into an invoice. Each takes the estimate's lock, is idempotent and returns its reasons rather than throwing. The
/// service checks no permission.
/// </summary>
public interface IEstimateCommandService
{
    /// <summary>
    /// Sends a draft: numbers it (a revision after the estimate it revises) and locks its offer.
    /// </summary>
    Task<EstimateCommandResult> SendAsync(string estimateId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records the customer's acceptance of a sent estimate that has not expired, and invoices what
    /// <see cref="Estimate.OnAcceptance"/> says.
    /// </summary>
    Task<EstimateCommandResult> AcceptAsync(string estimateId, EstimateAcceptanceRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records which optional lines and sections the customer chose on a sent estimate that has not expired, and works its
    /// totals out again, so the page shows what accepting it accepts. Refused for an estimate only a signature accepts:
    /// what is signed was fixed when it was sent.
    /// </summary>
    /// <param name="estimateId">The estimate.</param>
    /// <param name="selectedOptionIds">The ids of the optional lines and section headings chosen; the others are left out.</param>
    /// <param name="today">The day it is in the site's time zone, which decides whether the estimate has expired.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<EstimateCommandResult> ChooseOptionsAsync(string estimateId, IReadOnlyCollection<string> selectedOptionIds, DateOnly today, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records that the customer declined a sent estimate.
    /// </summary>
    Task<EstimateCommandResult> DeclineAsync(string estimateId, string reason, CancellationToken cancellationToken = default);

    /// <summary>
    /// Withdraws an estimate that was not invoiced.
    /// </summary>
    Task<EstimateCommandResult> CancelAsync(string estimateId, string reason, CancellationToken cancellationToken = default);

    /// <summary>
    /// Starts a revision of a sent, declined or expired estimate: a draft with its offer, numbered after it when sent.
    /// The estimate it revises is canceled and points at the revision.
    /// </summary>
    Task<EstimateCommandResult> ReviseAsync(string estimateId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Turns a sent or accepted estimate into a draft invoice: the whole of it, without the sections that became an order,
    /// or its deposit as a prepayment invoice. Converting again returns the invoice made the first time.
    /// </summary>
    Task<EstimateCommandResult> ConvertAsync(string estimateId, EstimateConversion conversion, CancellationToken cancellationToken = default);

    /// <summary>
    /// Invoices part of a sent or accepted estimate (progress invoicing): a percent of each line chosen, on a draft
    /// invoice whose lines bill that share of the line's quantity. A line is never invoiced past 100% across the
    /// estimate's invoices that are not void, and one that is on an order not at all; the estimate is
    /// <see cref="EstimateStatus.Invoiced"/> once every other line is fully invoiced.
    /// </summary>
    /// <param name="estimateId">The estimate.</param>
    /// <param name="percentByLine">The percent of each line to invoice now, by the line's id; lines left out are not invoiced.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<EstimateCommandResult> InvoiceProgressAsync(string estimateId, IReadOnlyDictionary<string, decimal> percentByLine, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets how much of each line of an estimate is invoiced, in percent, by the line's id, across its invoices that are
    /// not void.
    /// </summary>
    /// <param name="estimateId">The estimate.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<IReadOnlyDictionary<string, decimal>> GetInvoicedPercentsAsync(string estimateId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Expires the sent estimates whose expiry date is before <paramref name="today"/>, and returns how many.
    /// </summary>
    Task<int> ExpireDueAsync(DateOnly today, CancellationToken cancellationToken = default);

    /// <summary>
    /// Submits a draft whose margin or discount crosses a threshold of <see cref="EstimateApprovalSettings"/> for
    /// approval: it waits, locked, as <see cref="EstimateStatus.PendingApproval"/>, and the observers are told so an
    /// approval request can be made.
    /// </summary>
    /// <param name="estimateId">The estimate.</param>
    /// <param name="submittedBy">Who asks.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<EstimateCommandResult> SubmitForApprovalAsync(string estimateId, string submittedBy, CancellationToken cancellationToken = default);

    /// <summary>
    /// Approves or rejects an estimate waiting for approval: it is a draft again, which can be sent once approved as long
    /// as its offer does not change. Whoever submitted it can't approve it.
    /// </summary>
    /// <param name="estimateId">The estimate.</param>
    /// <param name="approve">Whether it is approved.</param>
    /// <param name="decidedBy">Who decides.</param>
    /// <param name="note">Why, required to reject.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<EstimateCommandResult> DecideApprovalAsync(string estimateId, bool approve, string decidedBy, string note, CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes back the approval an estimate waits for: it is a draft again, as before it was submitted, and is submitted
    /// again before it is sent. An estimate that doesn't wait, or waits for the approval of another offer, is left as it is.
    /// </summary>
    /// <param name="estimateId">The estimate.</param>
    /// <param name="offerHash">The fingerprint of the offer the approval was asked for.</param>
    /// <param name="reason">Why it is taken back, kept in the estimate's history, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<EstimateCommandResult> WithdrawApprovalAsync(string estimateId, string offerHash, string reason, CancellationToken cancellationToken = default);

    /// <summary>
    /// Turns a section of an accepted estimate into the record a conversion target makes, such as an order or a project, in
    /// its own unit of work under the estimate's lock, once: a section already converted returns what it made.
    /// A target that makes nothing is recorded as failed on the estimate and can be tried again.
    /// </summary>
    /// <param name="estimateId">The estimate.</param>
    /// <param name="sectionId">The section's id.</param>
    /// <param name="targetName">The target's name, or <see langword="null"/> for the one the section names.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<EstimateCommandResult> ConvertSectionAsync(string estimateId, string sectionId, string targetName, CancellationToken cancellationToken = default);
}

/// <summary>
/// What the customer gives when accepting an estimate.
/// </summary>
public sealed class EstimateAcceptanceRequest
{
    /// <summary>
    /// Gets or sets the name the customer typed; required.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the address they accepted from.
    /// </summary>
    public string IpAddress { get; set; }

    /// <summary>
    /// Gets or sets the signed-in user, if any. The evidence names them as the signer only when the estimate is billed to
    /// them; otherwise it says that another account was signed in.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets the user agent of the browser they accepted with.
    /// </summary>
    public string UserAgent { get; set; }

    /// <summary>
    /// Gets or sets the staff member who records an acceptance the customer gave somewhere else, such as on the phone.
    /// The evidence then keeps neither the staff member's address nor their browser.
    /// </summary>
    public string RecordedByUserId { get; set; }

    /// <summary>
    /// Gets or sets the statement the page showed next to the accept button, exactly as shown, such as that accepting means
    /// agreeing to the terms. The evidence keeps it with the estimate's terms. Leave it empty when the customer was shown
    /// none: the evidence then says so. It is ignored for an acceptance staff record, which no page showed the customer.
    /// </summary>
    public string StatementShown { get; set; }

    /// <summary>
    /// Gets or sets the SHA-256 of the text the page showed, when the page sends it back. The acceptance is refused when the
    /// estimate would show another text now, so the evidence never holds something the customer did not read.
    /// </summary>
    public string DocumentShownSha256 { get; set; }

    /// <summary>
    /// Gets or sets the day it is in the site's time zone, which decides whether the estimate has expired.
    /// </summary>
    public DateOnly Today { get; set; }

    /// <summary>
    /// Gets or sets the evidence of the signature that accepts the estimate, for a module that collected one. It is
    /// recorded as it is. Never take it from a request: whoever sets it says the customer signed. The time it was signed
    /// decides whether the estimate had expired.
    /// </summary>
    public AssentEvidence Evidence { get; set; }

    /// <summary>
    /// Gets or sets the ids of the optional lines and section headings the customer chose, or <see langword="null"/> to
    /// accept the options as they stand. Refused with <see cref="Evidence"/> and for an estimate only a signature accepts.
    /// </summary>
    public IReadOnlyCollection<string> SelectedOptionIds { get; set; }
}

/// <summary>
/// What an estimate command did.
/// </summary>
public sealed class EstimateCommandResult
{
    /// <summary>
    /// Gets whether the command did what it was asked.
    /// </summary>
    public bool Succeeded
        => Errors.Count == 0;

    /// <summary>
    /// Gets or sets the estimate as it is after the command: the new revision for a revise.
    /// </summary>
    public Estimate Estimate { get; set; }

    /// <summary>
    /// Gets or sets the revision a revise made.
    /// </summary>
    public Estimate Revision { get; set; }

    /// <summary>
    /// Gets or sets the invoice the command made, if it made one.
    /// </summary>
    public Invoice Invoice { get; set; }

    /// <summary>
    /// Gets or sets whether the command had been done already.
    /// </summary>
    public bool AlreadyDone { get; set; }

    /// <summary>
    /// Gets or sets whether the command was refused only because somebody else holds a lock it needs. Nothing was done, and
    /// the same command can be given again.
    /// </summary>
    public bool IsBusy { get; set; }

    /// <summary>
    /// Gets or sets the conversion of a section the command made, or found made.
    /// </summary>
    public EstimateConversionRecord Conversion { get; set; }

    /// <summary>
    /// Gets or sets whether the estimate was not sent because its margin or discount needs approval first.
    /// </summary>
    public bool NeedsApproval { get; set; }

    /// <summary>
    /// Gets why the command was refused.
    /// </summary>
    public IList<string> Errors { get; } = [];

    /// <summary>
    /// Adds a reason the command was refused.
    /// </summary>
    public EstimateCommandResult Fail(string message)
    {
        Errors.Add(message);

        return this;
    }
}

/// <summary>
/// Hears what happens to estimates, after it is saved. Every member has a default that does nothing.
/// </summary>
public interface IEstimateObserver
{
    /// <summary>
    /// Called after an estimate is sent.
    /// </summary>
    Task SentAsync(Estimate estimate, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called after the customer changes which optional lines and sections of a sent estimate are in the offer, and so its
    /// totals.
    /// </summary>
    Task OptionsChosenAsync(Estimate estimate, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called after the customer accepts an estimate.
    /// </summary>
    Task AcceptedAsync(Estimate estimate, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called after the customer declines an estimate.
    /// </summary>
    Task DeclinedAsync(Estimate estimate, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called after an estimate expires.
    /// </summary>
    Task ExpiredAsync(Estimate estimate, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called after an estimate is turned into an invoice.
    /// </summary>
    Task ConvertedAsync(Estimate estimate, Invoice invoice, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called after an estimate is canceled, or replaced by a revision (<see cref="Estimate.ReplacedById"/>).
    /// </summary>
    Task CanceledAsync(Estimate estimate, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called after an estimate is submitted for approval of its margin or discount.
    /// </summary>
    Task ApprovalRequestedAsync(Estimate estimate, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called after the approval of an estimate is decided; <see cref="Estimate.MarginApproval"/> says how.
    /// </summary>
    Task ApprovalDecidedAsync(Estimate estimate, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>
    /// Called after a section of an estimate is turned into a record by a conversion target.
    /// </summary>
    Task SectionConvertedAsync(Estimate estimate, EstimateConversionRecord conversion, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
