using System.Globalization;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Numbering;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Signatures.Core.Services;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Signatures.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Invoicing.Core.Services;

/// <summary>
/// The default <see cref="IEstimateCommandService"/>. Each command runs under the estimate's lock, in one unit of work.
/// </summary>
public sealed class DefaultEstimateCommandService : IEstimateCommandService
{
    private const int MaxNumberAttempts = 1000;
    private const int ExpiryBatch = 100;

    private readonly IEstimateStore _store;
    private readonly IEstimateManager _estimates;
    private readonly EstimatePricing _pricing;
    private readonly EstimateInvoices _invoicing;
    private readonly EstimateHistory _history;
    private readonly IEstimateMarginService _margins;
    private readonly INumberSeries _numberSeries;
    private readonly IDistributedLock _distributedLock;
    private readonly ISession _session;
    private readonly ILocalClock _localClock;
    private readonly IClock _clock;
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    public DefaultEstimateCommandService(
        IEstimateStore store,
        IEstimateManager estimates,
        EstimatePricing pricing,
        EstimateInvoices invoicing,
        EstimateHistory history,
        IEstimateMarginService margins,
        INumberSeries numberSeries,
        IDistributedLock distributedLock,
        ISession session,
        ILocalClock localClock,
        IClock clock,
        IServiceProvider serviceProvider,
        ILogger<DefaultEstimateCommandService> logger,
        IStringLocalizer<DefaultEstimateCommandService> stringLocalizer)
    {
        _store = store;
        _estimates = estimates;
        _pricing = pricing;
        _invoicing = invoicing;
        _history = history;
        _margins = margins;
        _numberSeries = numberSeries;
        _distributedLock = distributedLock;
        _session = session;
        _localClock = localClock;
        _clock = clock;
        _serviceProvider = serviceProvider;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public Task<EstimateCommandResult> SendAsync(string estimateId, CancellationToken cancellationToken = default)

        // An offer can promise to deduct a prepayment. Looking which are free, and saving the promise, are one step.
        => RunDeductingAsync(estimateId, async (estimate, result) =>
        {
            if (estimate.Status == EstimateStatus.Sent)
            {
                result.AlreadyDone = true;

                return null;
            }

            if (estimate.Status != EstimateStatus.Draft)
            {
                result.Fail(S["Only a draft estimate can be sent."]);

                return null;
            }

            var settings = await _pricing.GetSettingsAsync();
            var today = await GetTodayAsync();

            estimate.Currency = string.IsNullOrWhiteSpace(estimate.Currency) ? settings.DefaultCurrency : estimate.Currency.Trim().ToUpperInvariant();
            estimate.Notes ??= settings.DefaultNotes;
            estimate.Terms ??= settings.DefaultTerms;
            estimate.Footer ??= settings.DefaultFooter;

            foreach (var error in InvoiceIssueRules.ValidateForIssue(estimate))
            {
                result.Fail(InvoiceIssueMessages.Describe(error, estimate, S));
            }

            if (!result.Succeeded)
            {
                return null;
            }

            await _pricing.PriceAsync(estimate, settings, today, cancellationToken);

            foreach (var error in InvoiceIssueRules.ValidateTotals(estimate))
            {
                result.Fail(InvoiceIssueMessages.Describe(error, estimate, S));
            }

            if (!result.Succeeded)
            {
                return null;
            }

            // A margin or discount past a threshold is sent only as it was approved.
            var margin = await _margins.ComputeAsync(estimate, cancellationToken);

            if (margin.RequiresApproval && !IsApproved(estimate))
            {
                result.NeedsApproval = true;
                result.Fail(S["This estimate needs approval before it is sent. {0} Submit it for approval.", string.Join(" ", margin.Reasons)]);

                return null;
            }

            var number = await NextNumberAsync(estimate, cancellationToken);

            if (number is null)
            {
                result.Fail(S["The estimate number series keeps giving numbers other estimates already hold. Change its format under 'Settings' > 'Business documents' > 'Number series'."]);

                return null;
            }

            var now = _clock.UtcNow;

            estimate.Number = number;
            estimate.BaseNumber ??= number;
            estimate.Status = EstimateStatus.Sent;
            estimate.IssueDate ??= today;
            estimate.ExpiryDate ??= today.AddDays(Math.Clamp(settings.EstimateValidDays <= 0 ? 30 : settings.EstimateValidDays, 1, 3650));
            estimate.IssuedUtc = now;
            estimate.SentUtc = now;

            // Modules freeze what they add to the offer, or refuse it, before it is saved as sent.
            foreach (var handler in _serviceProvider.GetServices<IEstimateLifecycleHandler>())
            {
                foreach (var error in await handler.SendingAsync(estimate, cancellationToken) ?? [])
                {
                    result.Fail(error);
                }
            }

            if (!result.Succeeded)
            {
                return null;
            }

            _history.Add(estimate, DocumentEventKinds.Sent, S["Sent as {0}, valid until {1:d}.", number, estimate.ExpiryDate.Value.ToDateTime(TimeOnly.MinValue)].Value);

            return observer => observer.SentAsync(estimate, cancellationToken);
        }, cancellationToken);

    /// <inheritdoc/>
    public async Task<EstimateCommandResult> AcceptAsync(string estimateId, EstimateAcceptanceRequest request, CancellationToken cancellationToken = default)
    {
        var result = await AcceptCoreAsync(estimateId, request, cancellationToken);

        // Each section that names what it becomes is converted once, in its own unit of work, after the acceptance is saved.
        if (result.Succeeded && !result.AlreadyDone && result.Estimate is { } accepted)
        {
            foreach (var section in EstimateSections.Of(accepted).Where(section => section.IsIncluded && section.ConversionTarget is not null).ToList())
            {
                try
                {
                    await ConvertSectionAsync(estimateId, section.Id, targetName: null, cancellationToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex, "The section '{SectionId}' of the accepted estimate '{EstimateId}' could not be converted; it can be converted from the estimate's page.", section.Id.SanitizeLogValue(), estimateId.SanitizeLogValue());
                }
            }
        }

        return result;
    }

    private Task<EstimateCommandResult> AcceptCoreAsync(string estimateId, EstimateAcceptanceRequest request, CancellationToken cancellationToken)
        => RunDeductingAsync(estimateId, async (estimate, result) =>
        {
            ArgumentNullException.ThrowIfNull(request);

            if (estimate.Status is EstimateStatus.Accepted or EstimateStatus.Invoiced && estimate.HasAcceptance())
            {
                result.AlreadyDone = true;

                return null;
            }

            if (estimate.Status != EstimateStatus.Sent)
            {
                result.Fail(S["This estimate can no longer be accepted."]);

                return null;
            }

            if (estimate.RequiresSignature && request.Evidence is null)
            {
                result.Fail(S["This estimate is accepted by signing it online."]);

                return null;
            }

            // A signature counts from the day it was made, however long after it this runs.
            var acceptedOn = request.Evidence is { } evidence
                ? DateOnly.FromDateTime((await _localClock.ConvertToLocalAsync(new DateTimeOffset(DateTime.SpecifyKind(evidence.SignedUtc, DateTimeKind.Utc)))).DateTime)
                : request.Today;

            if (estimate.ExpiryDate is { } expiry && expiry < acceptedOn)
            {
                result.Fail(S["This estimate expired on {0:d}. Ask for a new one.", expiry.ToDateTime(TimeOnly.MinValue)]);

                return null;
            }

            var name = (request.Evidence?.SignerName ?? request.Name)?.Trim();

            if (string.IsNullOrEmpty(name))
            {
                result.Fail(S["Type your name to accept the estimate."]);

                return null;
            }

            // The customer accepts the document as they chose it. One a signature accepts was fixed when it was sent.
            if (request.SelectedOptionIds is not null)
            {
                await ApplyChoicesAsync(estimate, request.SelectedOptionIds, result, cancellationToken);

                if (!result.Succeeded)
                {
                    return null;
                }
            }

            // What the customer accepts is the document their page shows, with what the template and other modules add to it.
            var document = await _serviceProvider.GetRequiredService<IInvoiceDocumentBuilder>().BuildAsync(estimate, cancellationToken);
            var documentText = EstimateAcceptanceText.Write(estimate, document);

            if (!string.IsNullOrEmpty(request.DocumentShownSha256) && !AssentHashing.Matches(documentText, request.DocumentShownSha256))
            {
                result.Fail(S["The estimate changed while you read it. Read it again, then accept it."]);

                return null;
            }

            var now = _clock.UtcNow;
            var recorded = !string.IsNullOrEmpty(request.RecordedByUserId);
            var isCustomer = !string.IsNullOrEmpty(request.UserId) && estimate.BillTo?.Party == new PartyRef(PartyKinds.User, request.UserId);
            var statement = recorded ? null : request.StatementShown?.Trim();

            // The evidence is kept the way every signature and assent is. An acceptance staff record for the customer
            // keeps neither the staff member's address nor their browser: they are not the customer's. The statement is the
            // one the customer was shown, or none; the terms themselves are part of the text of the estimate either way.
            // A signature a module collected brings its own.
            estimate.AcceptanceEvidence = request.Evidence ?? await _serviceProvider.GetRequiredService<IAssentEvidenceFactory>().CreateAsync(new AssentCapture
            {
                Method = recorded ? AssentMethod.Recorded : AssentMethod.Typed,
                SignerName = name,
                SignerUserId = !recorded && isCustomer ? request.UserId : null,
                OtherSignedInUserId = recorded || isCustomer ? null : request.UserId,
                RecordedByUserId = request.RecordedByUserId,
                DocumentTitle = S["Estimate {0}", estimate.Number].Value,
                DocumentVersion = estimate.Revision.ToString(CultureInfo.InvariantCulture),
                DocumentText = documentText,
                DocumentFormat = EstimateAcceptanceText.Format,
                KeepDocumentText = true,
                ConsentText = string.IsNullOrEmpty(statement) || string.IsNullOrWhiteSpace(estimate.Terms)
                    ? statement ?? string.Empty
                    : statement + "\n\n" + estimate.Terms.Trim(),
                ConsentTextVersion = 0,
                TypedName = recorded ? null : name,
                RemoteAddress = recorded ? null : request.IpAddress,
                UserAgent = recorded ? null : request.UserAgent,
            }, cancellationToken);
            estimate.Status = EstimateStatus.Accepted;
            estimate.ClosedUtc = now;

            _history.Add(estimate, DocumentEventKinds.Accepted, S["Accepted by {0}.", name].Value, actorName: name);

            Invoice invoice = null;

            // The sections that become an order right after this are paid with it, so the invoice made now leaves them out.
            var toOrder = EstimateOrders.GetOrderedOnAcceptance(estimate);

            // An offer of recurring lines alone has nothing to invoice once.
            if (estimate.OnAcceptance == EstimateConversion.Deposit || estimate.OnAcceptance == EstimateConversion.Full && EstimateInvoices.HasOneTimeAmount(estimate, toOrder))
            {
                invoice = await _invoicing.ConvertAsync(estimate, estimate.OnAcceptance, toOrder, result, cancellationToken);
            }
            else if (estimate.OnAcceptance == EstimateConversion.Full && toOrder.Count > 0)
            {
                _history.Add(estimate, DocumentEventKinds.Note, S["No invoice was made, because all that is billed once becomes an order: {0}.", string.Join(", ", toOrder.Select(_invoicing.TitleOf))].Value + _invoicing.DescribeFeesOutsideOrders(estimate));
            }

            result.Invoice = invoice;

            return async observer =>
            {
                await observer.AcceptedAsync(estimate, cancellationToken);

                if (invoice is not null)
                {
                    await observer.ConvertedAsync(estimate, invoice, cancellationToken);
                }
            };
        }, cancellationToken);

    /// <inheritdoc/>
    public Task<EstimateCommandResult> ChooseOptionsAsync(string estimateId, IReadOnlyCollection<string> selectedOptionIds, DateOnly today, CancellationToken cancellationToken = default)
        => RunAsync(estimateId, async (estimate, result) =>
        {
            if (estimate.Status != EstimateStatus.Sent || estimate.ExpiryDate is { } expiry && expiry < today)
            {
                result.Fail(S["This estimate can no longer be changed."]);

                return null;
            }

            if (!await ApplyChoicesAsync(estimate, selectedOptionIds ?? [], result, cancellationToken))
            {
                result.AlreadyDone = result.Succeeded;

                return null;
            }

            var chosen = EstimateSections.IncludedLines(estimate).Where(line => line.EstimateOptions?.Optional == true).Select(line => line.Name).ToList();

            _history.Add(estimate, DocumentEventKinds.Note, chosen.Count == 0
                ? S["The customer left out every option."].Value
                : S["The customer chose the options: {0}.", string.Join(", ", chosen)].Value);

            return observer => observer.OptionsChosenAsync(estimate, cancellationToken);
        }, cancellationToken);

    // Sets which optional lines and sections are in the offer, and works the totals out again with the prices as sent.
    // Returns whether anything changed. What a signature accepts, or an invoice bills already, no longer changes.
    private async Task<bool> ApplyChoicesAsync(Estimate estimate, IEnumerable<string> selectedOptionIds, EstimateCommandResult result, CancellationToken cancellationToken)
    {
        var chosen = selectedOptionIds.Where(id => !string.IsNullOrEmpty(id)).ToHashSet(StringComparer.Ordinal);
        var changes = estimate.Lines
            .Where(line => line?.EstimateOptions is { Optional: true } options && options.Selected != chosen.Contains(line.Id))
            .ToList();

        if (changes.Count == 0)
        {
            return false;
        }

        if (estimate.RequiresSignature)
        {
            result.Fail(S["What this estimate offers was fixed when it was sent to be signed. Ask for a new one to change it."]);

            return false;
        }

        if (estimate.InvoiceIds.Count > 0)
        {
            result.Fail(S["Part of this estimate was invoiced already, so its options can't be changed. Ask for a new one."]);

            return false;
        }

        foreach (var line in changes)
        {
            line.EstimateOptions.Selected = !line.EstimateOptions.Selected;
        }

        await _pricing.RecalculateAsync(estimate, cancellationToken);

        return true;
    }

    /// <inheritdoc/>
    public Task<EstimateCommandResult> DeclineAsync(string estimateId, string reason, CancellationToken cancellationToken = default)
        => RunAsync(estimateId, async (estimate, result) =>
        {
            if (estimate.Status == EstimateStatus.Declined)
            {
                result.AlreadyDone = true;

                return null;
            }

            if (estimate.Status != EstimateStatus.Sent)
            {
                result.Fail(S["This estimate can no longer be declined."]);

                return null;
            }

            if (!await CanCloseAsync(estimate, EstimateStatus.Declined, result, cancellationToken))
            {
                return null;
            }

            estimate.Status = EstimateStatus.Declined;
            estimate.DeclineReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
            estimate.ClosedUtc = _clock.UtcNow;

            _history.Add(estimate, DocumentEventKinds.Declined, estimate.DeclineReason is null ? S["Declined by the customer."].Value : S["Declined by the customer: {0}", estimate.DeclineReason].Value);

            return observer => observer.DeclinedAsync(estimate, cancellationToken);
        }, cancellationToken);

    /// <inheritdoc/>
    public Task<EstimateCommandResult> CancelAsync(string estimateId, string reason, CancellationToken cancellationToken = default)
        => RunAsync(estimateId, async (estimate, result) =>
        {
            if (estimate.Status == EstimateStatus.Canceled)
            {
                result.AlreadyDone = true;

                return null;
            }

            if (estimate.Status == EstimateStatus.Invoiced && await _invoicing.HasInvoiceAsync(estimate, cancellationToken))
            {
                result.Fail(S["An invoiced estimate can't be canceled. Void or credit its invoice instead."]);

                return null;
            }

            if (!await CanCloseAsync(estimate, EstimateStatus.Canceled, result, cancellationToken))
            {
                return null;
            }

            estimate.Status = EstimateStatus.Canceled;
            estimate.ClosedUtc = _clock.UtcNow;

            _history.Add(estimate, DocumentEventKinds.Canceled, string.IsNullOrWhiteSpace(reason) ? S["Canceled."].Value : S["Canceled: {0}", reason.Trim()].Value);

            return observer => observer.CanceledAsync(estimate, cancellationToken);
        }, cancellationToken);

    /// <inheritdoc/>
    public Task<EstimateCommandResult> ReviseAsync(string estimateId, CancellationToken cancellationToken = default)
        => RunAsync(estimateId, async (estimate, result) =>
        {
            if (estimate.Status is not (EstimateStatus.Sent or EstimateStatus.Declined or EstimateStatus.Expired))
            {
                result.Fail(S["Only a sent, declined or expired estimate can be revised."]);

                return null;
            }

            if (!await CanCloseAsync(estimate, EstimateStatus.Canceled, result, cancellationToken))
            {
                return null;
            }

            var revision = await _estimates.NewAsync();

            revision.Revision = estimate.Revision + 1;
            revision.BaseNumber = estimate.BaseNumber ?? estimate.Number;
            revision.RevisionOfId = estimate.ItemId;
            revision.BillTo = EstimateCopies.CopyParty(estimate.BillTo);
            revision.Currency = estimate.Currency;
            revision.PricesIncludeTax = estimate.PricesIncludeTax;
            revision.Lines = [.. estimate.Lines.Select(line => EstimateCopies.CopyLine(line, keepId: true))];
            revision.Charges = [.. estimate.Charges.Select(EstimateCopies.CopyCharge)];
            revision.Notes = estimate.Notes;
            revision.Terms = estimate.Terms;
            revision.Footer = estimate.Footer;
            revision.InternalNote = estimate.InternalNote;
            revision.PurchaseOrderNumber = estimate.PurchaseOrderNumber;
            revision.Reference = estimate.Reference;
            revision.TemplateId = estimate.TemplateId;
            revision.DepositPercent = estimate.DepositPercent;
            revision.DepositAmount = estimate.DepositAmount;
            revision.OnAcceptance = estimate.OnAcceptance;
            revision.OpportunityId = estimate.OpportunityId;

            _history.Add(revision, DocumentEventKinds.Created, S["Revision {0} of {1}.", revision.Revision, revision.BaseNumber].Value);

            foreach (var handler in _serviceProvider.GetServices<IEstimateLifecycleHandler>())
            {
                await handler.RevisingAsync(estimate, revision, cancellationToken);
            }

            // The draft shows what it comes to before anyone saves it again.
            await _pricing.PriceAsync(revision, await _pricing.GetSettingsAsync(), issueDate: null, cancellationToken);
            await _estimates.CreateAsync(revision);

            estimate.Status = EstimateStatus.Canceled;
            estimate.ReplacedById = revision.ItemId;
            estimate.ClosedUtc = _clock.UtcNow;

            _history.Add(estimate, DocumentEventKinds.Canceled, S["Replaced by revision {0}.", revision.Revision].Value);

            result.Revision = revision;

            return observer => observer.CanceledAsync(estimate, cancellationToken);
        }, cancellationToken);

    /// <inheritdoc/>
    public Task<EstimateCommandResult> ConvertAsync(string estimateId, EstimateConversion conversion, CancellationToken cancellationToken = default)
        => RunDeductingAsync(estimateId, async (estimate, result) =>
        {
            if (conversion == EstimateConversion.None)
            {
                result.Fail(S["Choose what to invoice: the whole estimate or its deposit."]);

                return null;
            }

            if (estimate.Status is not (EstimateStatus.Sent or EstimateStatus.Accepted or EstimateStatus.Invoiced))
            {
                result.Fail(S["Only a sent or accepted estimate can be invoiced."]);

                return null;
            }

            if (NeedsSignature(estimate, result))
            {
                return null;
            }

            var ordered = EstimateOrders.GetOrdered(estimate);

            if (conversion == EstimateConversion.Full && !EstimateInvoices.HasOneTimeAmount(estimate, ordered))
            {
                result.Fail(ordered.Count == 0
                    ? S["This estimate has only recurring lines, so there is nothing to invoice once."].Value
                    : S["Nothing is left to invoice, because all that is billed once is on an order already: {0}.", await _invoicing.DescribeOrdersAsync(estimate, ordered, cancellationToken)].Value + _invoicing.DescribeFeesOutsideOrders(estimate));

                return null;
            }

            if (conversion == EstimateConversion.Full &&
                (await _invoicing.GetInvoicedPercentsAsync(estimate, cancellationToken)).Values.Any(percent => percent > 0m) &&
                !await _invoicing.HasFullInvoiceAsync(estimate, cancellationToken))
            {
                result.Fail(S["Part of this estimate was invoiced already. Invoice the rest in part, with the percent left of each line."]);

                return null;
            }

            var invoice = await _invoicing.ConvertAsync(estimate, conversion, ordered, result, cancellationToken);

            if (invoice is null)
            {
                return null;
            }

            result.Invoice = invoice;

            return observer => observer.ConvertedAsync(estimate, invoice, cancellationToken);
        }, cancellationToken);

    /// <inheritdoc/>
    public Task<EstimateCommandResult> InvoiceProgressAsync(string estimateId, IReadOnlyDictionary<string, decimal> percentByLine, CancellationToken cancellationToken = default)
        => RunAsync(estimateId, async (estimate, result) =>
        {
            if (estimate.Status is not (EstimateStatus.Sent or EstimateStatus.Accepted))
            {
                result.Fail(S["Only a sent or accepted estimate that is not fully invoiced can be invoiced in part."]);

                return null;
            }

            if (NeedsSignature(estimate, result))
            {
                return null;
            }

            var chosen = (percentByLine ?? new Dictionary<string, decimal>())
                .Where(pair => pair.Value > 0m)
                .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);

            if (chosen.Count == 0)
            {
                result.Fail(S["Enter the percent of at least one line to invoice now."]);

                return null;
            }

            if (await _invoicing.InvoicePartAsync(estimate, chosen, result, cancellationToken) is not { } invoice)
            {
                return null;
            }

            result.Invoice = invoice;

            return observer => observer.ConvertedAsync(estimate, invoice, cancellationToken);
        }, cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyDictionary<string, decimal>> GetInvoicedPercentsAsync(string estimateId, CancellationToken cancellationToken = default)
    {
        var estimate = string.IsNullOrEmpty(estimateId) ? null : await _store.FindByIdAsync(estimateId, cancellationToken);

        return estimate is null ? new Dictionary<string, decimal>() : await _invoicing.GetInvoicedPercentsAsync(estimate, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<int> ExpireDueAsync(DateOnly today, CancellationToken cancellationToken = default)
    {
        var expired = 0;

        foreach (var candidate in await _store.ListExpiringAsync(today, ExpiryBatch, cancellationToken))
        {
            var result = await RunAsync(candidate.ItemId, async (estimate, result) =>
            {
                if (estimate.Status != EstimateStatus.Sent || estimate.ExpiryDate is not { } expiry || expiry >= today)
                {
                    result.AlreadyDone = true;

                    return null;
                }

                // Signed in time, and waiting to be accepted: it doesn't expire.
                if (!await CanCloseAsync(estimate, EstimateStatus.Expired, result, cancellationToken))
                {
                    return null;
                }

                estimate.Status = EstimateStatus.Expired;
                estimate.ClosedUtc = _clock.UtcNow;

                _history.Add(estimate, DocumentEventKinds.Expired, S["Expired unanswered after {0:d}.", expiry.ToDateTime(TimeOnly.MinValue)].Value);

                return observer => observer.ExpiredAsync(estimate, cancellationToken);
            }, cancellationToken);

            if (result.Succeeded && !result.AlreadyDone)
            {
                expired++;
            }
        }

        return expired;
    }

    /// <inheritdoc/>
    public Task<EstimateCommandResult> SubmitForApprovalAsync(string estimateId, string submittedBy, CancellationToken cancellationToken = default)
        => RunAsync(estimateId, async (estimate, result) =>
        {
            if (estimate.Status == EstimateStatus.PendingApproval)
            {
                result.AlreadyDone = true;

                return null;
            }

            if (estimate.Status != EstimateStatus.Draft)
            {
                result.Fail(S["Only a draft estimate can be submitted for approval."]);

                return null;
            }

            var settings = await _pricing.GetSettingsAsync();

            estimate.Currency = string.IsNullOrWhiteSpace(estimate.Currency) ? settings.DefaultCurrency : estimate.Currency.Trim().ToUpperInvariant();

            await _pricing.PriceAsync(estimate, settings, estimate.IssueDate ?? await GetTodayAsync(), cancellationToken);

            var margin = await _margins.ComputeAsync(estimate, cancellationToken);

            if (!margin.RequiresApproval)
            {
                result.Fail(S["This estimate's margin and discount need no approval: send it."]);

                return null;
            }

            estimate.Status = EstimateStatus.PendingApproval;
            estimate.MarginApproval = new EstimateMarginApproval
            {
                Status = EstimateApprovalStatus.Pending,
                OfferHash = EstimateOfferHash.Compute(estimate),
                MarginPercent = margin.MarginPercent,
                DiscountPercent = margin.DiscountPercent,
                Reasons = [.. margin.Reasons],
                SubmittedBy = string.IsNullOrWhiteSpace(submittedBy) ? null : submittedBy.Trim(),
                SubmittedUtc = _clock.UtcNow,
            };

            _history.Add(estimate, DocumentEventKinds.Submitted, S["Submitted for approval. {0}", string.Join(" ", margin.Reasons)].Value);

            return observer => observer.ApprovalRequestedAsync(estimate, cancellationToken);
        }, cancellationToken);

    /// <inheritdoc/>
    public Task<EstimateCommandResult> DecideApprovalAsync(string estimateId, bool approve, string decidedBy, string note, CancellationToken cancellationToken = default)
        => RunAsync(estimateId, (estimate, result) =>
        {
            var wanted = approve ? EstimateApprovalStatus.Approved : EstimateApprovalStatus.Rejected;

            if (estimate.Status != EstimateStatus.PendingApproval)
            {
                if (estimate.MarginApproval?.Status == wanted)
                {
                    result.AlreadyDone = true;
                }
                else
                {
                    result.Fail(S["This estimate is not waiting for approval."]);
                }

                return Task.FromResult<Func<IEstimateObserver, Task>>(null);
            }

            var decider = string.IsNullOrWhiteSpace(decidedBy) ? null : decidedBy.Trim();
            var reason = string.IsNullOrWhiteSpace(note) ? null : note.Trim();

            if (approve && decider is not null && string.Equals(decider, estimate.MarginApproval?.SubmittedBy, StringComparison.OrdinalIgnoreCase))
            {
                result.Fail(S["Whoever submitted an estimate for approval can't approve it: someone else must."]);

                return Task.FromResult<Func<IEstimateObserver, Task>>(null);
            }

            if (!approve && reason is null)
            {
                result.Fail(S["Say why the estimate is rejected."]);

                return Task.FromResult<Func<IEstimateObserver, Task>>(null);
            }

            estimate.Status = EstimateStatus.Draft;
            estimate.MarginApproval ??= new EstimateMarginApproval();
            estimate.MarginApproval.Status = wanted;
            estimate.MarginApproval.DecidedBy = decider;
            estimate.MarginApproval.DecidedUtc = _clock.UtcNow;
            estimate.MarginApproval.Note = reason;

            _history.Add(estimate, approve ? DocumentEventKinds.Approved : DocumentEventKinds.Rejected, approve
                ? S["Approved by {0}. It can be sent as it is.", decider ?? S["an approver"].Value].Value
                : S["Rejected by {0}: {1}", decider ?? S["an approver"].Value, reason].Value);

            return Task.FromResult<Func<IEstimateObserver, Task>>(observer => observer.ApprovalDecidedAsync(estimate, cancellationToken));
        }, cancellationToken);

    /// <inheritdoc/>
    public Task<EstimateCommandResult> WithdrawApprovalAsync(string estimateId, string offerHash, string reason, CancellationToken cancellationToken = default)
        => RunAsync(estimateId, (estimate, result) =>
        {
            // Decided, canceled or submitted again with another offer since: there is nothing to take back.
            if (estimate.Status != EstimateStatus.PendingApproval || !string.Equals(estimate.MarginApproval?.OfferHash, offerHash, StringComparison.Ordinal))
            {
                result.AlreadyDone = true;

                return Task.FromResult<Func<IEstimateObserver, Task>>(null);
            }

            estimate.Status = EstimateStatus.Draft;
            estimate.MarginApproval = null;

            _history.Add(estimate, DocumentEventKinds.Note, string.IsNullOrWhiteSpace(reason)
                ? S["The approval request was withdrawn, so the estimate is a draft again."].Value
                : S["The approval request was withdrawn, so the estimate is a draft again. Reason: {0}", reason.Trim()].Value);

            return Task.FromResult<Func<IEstimateObserver, Task>>(null);
        }, cancellationToken);

    /// <inheritdoc/>
    public Task<EstimateCommandResult> ConvertSectionAsync(string estimateId, string sectionId, string targetName, CancellationToken cancellationToken = default)
        => RunAsync(estimateId, async (estimate, result) =>
        {
            if (estimate.Status is not (EstimateStatus.Accepted or EstimateStatus.Invoiced))
            {
                result.Fail(S["Only the sections of an accepted estimate can be turned into other records."]);

                return null;
            }

            var section = EstimateSections.Find(estimate, sectionId);

            if (section is null || !section.IsIncluded)
            {
                result.Fail(S["This section is not in the estimate the customer accepted."]);

                return null;
            }

            var record = estimate.Conversions.FirstOrDefault(conversion => string.Equals(conversion.SectionId, section.Id, StringComparison.Ordinal));

            if (record is { Status: EstimateConversionStatus.Done })
            {
                result.AlreadyDone = true;
                result.Conversion = record;

                return null;
            }

            var name = string.IsNullOrWhiteSpace(targetName) ? section.ConversionTarget : targetName.Trim();
            var target = string.IsNullOrEmpty(name)
                ? null
                : _serviceProvider.GetServices<IEstimateConversionTarget>().FirstOrDefault(candidate => string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase));

            if (target is null)
            {
                result.Fail(string.IsNullOrEmpty(name) ? S["Choose what to turn the section into."] : S["Nothing named {0} can be made from an estimate here. Is its feature on?", name]);

                return null;
            }

            if (record is null)
            {
                record = new EstimateConversionRecord { SectionId = section.Id };
                estimate.Conversions.Add(record);
            }

            var title = _invoicing.TitleOf(section);
            var refusal = EstimateOrders.IsOrder(target.Name) ? await _invoicing.RefuseOrderAsync(estimate, section, cancellationToken) : null;
            var canConvert = refusal is null && target.CanConvert(estimate, section);
            var made = canConvert ? await target.ConvertAsync(estimate, section, cancellationToken) : null;

            record.Target = target.Name;
            record.Attempts++;
            record.CreatedUtc = _clock.UtcNow;
            result.Conversion = record;

            if (string.IsNullOrEmpty(made))
            {
                record.Status = EstimateConversionStatus.Failed;
                var general = canConvert
                    ? S["Making a {0} from the section failed. Check what it needs and try again.", target.Name].Value
                    : S["A {0} can't be made from this section.", target.Name].Value;

                // The target's own words say what to change, such as the lines an order can't hold.
                record.Error = refusal ?? (target.ExplainRefusal(estimate, section) is { Length: > 0 } reason ? reason : general);

                _history.Add(estimate, DocumentEventKinds.Note, S["Section {0}: {1}", title, record.Error].Value);

                return null;
            }

            record.Status = EstimateConversionStatus.Done;
            record.TargetRef = made;
            record.Error = null;

            // With the order made, all of the estimate can be on an order or an invoice.
            if (EstimateOrders.IsOrder(target.Name) && await _invoicing.IsFullyInvoicedAsync(estimate, cancellationToken))
            {
                estimate.Status = EstimateStatus.Invoiced;
            }

            _history.Add(estimate, DocumentEventKinds.Converted, EstimateOrders.IsOrder(target.Name)
                ? S["Section {0} became an order, so no invoice of this estimate bills it.", await _invoicing.DescribeOrdersAsync(estimate, [section], cancellationToken)].Value
                : S["Section {0} was turned into {1} {2}.", title, target.Name, made].Value);

            return observer => observer.SectionConvertedAsync(estimate, record, cancellationToken);
        }, cancellationToken);

    // Approved, and the offer is still the one approved.
    private static bool IsApproved(Estimate estimate)
        => estimate.MarginApproval is { Status: EstimateApprovalStatus.Approved } approval &&
            string.Equals(approval.OfferHash, EstimateOfferHash.Compute(estimate), StringComparison.Ordinal);

    private bool NeedsSignature(Estimate estimate, EstimateCommandResult result)
    {
        if (!estimate.RequiresSignature || estimate.HasAcceptance())
        {
            return false;
        }

        result.Fail(S["The customer hasn't signed this estimate yet, so it can't be invoiced."]);

        return true;
    }

    // Asks the modules that take part whether the estimate can stop being open. One the customer signed can't.
    private async Task<bool> CanCloseAsync(Estimate estimate, EstimateStatus status, EstimateCommandResult result, CancellationToken cancellationToken)
    {
        foreach (var handler in _serviceProvider.GetServices<IEstimateLifecycleHandler>())
        {
            foreach (var error in await handler.ClosingAsync(estimate, status, cancellationToken) ?? [])
            {
                result.Fail(error);
            }
        }

        return result.Succeeded;
    }

    private async Task<string> NextNumberAsync(Estimate estimate, CancellationToken cancellationToken)
    {
        if (estimate.Revision > 1 && !string.IsNullOrEmpty(estimate.BaseNumber))
        {
            var revised = $"{estimate.BaseNumber}-{estimate.Revision}";

            return await _store.FindByNumberAsync(revised, cancellationToken) is null ? revised : null;
        }

        for (var attempt = 0; attempt < MaxNumberAttempts; attempt++)
        {
            var number = await _numberSeries.NextAsync(InvoicingConstants.EstimateNumberSeries, null, cancellationToken);

            if (await _store.FindByNumberAsync(number.Text, cancellationToken) is null)
            {
                return number.Text;
            }
        }

        return null;
    }

    // Runs a command that may take prepayments off an invoice. No other invoice can take the same ones off until it is saved.
    private async Task<EstimateCommandResult> RunDeductingAsync(
        string estimateId,
        Func<Estimate, EstimateCommandResult, Task<Func<IEstimateObserver, Task>>> command,
        CancellationToken cancellationToken)
    {
        var (locker, locked) = await InvoicePrepayments.TryAcquireLockAsync(_distributedLock);

        if (!locked)
        {
            return new EstimateCommandResult { IsBusy = true }.Fail(S["Another estimate or invoice is being saved right now. Try again in a moment."]);
        }

        await using (locker)
        {
            return await RunAsync(estimateId, command, cancellationToken);
        }
    }

    // Runs one command under the estimate's lock, saves what it changed with the rest of the unit of work, and tells the
    // observers after the save.
    private async Task<EstimateCommandResult> RunAsync(
        string estimateId,
        Func<Estimate, EstimateCommandResult, Task<Func<IEstimateObserver, Task>>> command,
        CancellationToken cancellationToken)
    {
        var result = new EstimateCommandResult();

        if (string.IsNullOrEmpty(estimateId))
        {
            return result.Fail(S["The estimate could not be found."]);
        }

        var (locker, locked) = await EstimateLocks.TryAcquireAsync(_distributedLock, estimateId);

        if (!locked)
        {
            result.IsBusy = true;

            return result.Fail(S["This estimate is being changed by someone else. Try again in a moment."]);
        }

        await using var _ = locker;

        var estimate = await _store.FindByIdAsync(estimateId, cancellationToken);

        if (estimate is null)
        {
            return result.Fail(S["The estimate could not be found."]);
        }

        result.Estimate = estimate;

        Func<IEstimateObserver, Task> notify;

        try
        {
            notify = await command(estimate, result);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            await _session.CancelAsync();

            throw;
        }

        if (result.AlreadyDone && result.Invoice is null && result.Revision is null)
        {
            return result;
        }

        if (!result.Succeeded)
        {
            await _session.CancelAsync();

            return result;
        }

        estimate.ModifiedUtc = _clock.UtcNow;

        try
        {
            await _store.UpdateAsync(estimate, cancellationToken);
            await _session.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyException)
        {
            await _session.CancelAsync();

            return result.Fail(S["This estimate was changed by someone else while you were working on it. Reload it and try again."]);
        }

        if (result.Revision is not null)
        {
            result.Estimate = result.Revision;
        }

        if (notify is not null)
        {
            foreach (var observer in _serviceProvider.GetServices<IEstimateObserver>())
            {
                try
                {
                    await notify(observer);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex, "An estimate observer '{Observer}' failed on estimate '{EstimateId}'.", observer.GetType().FullName, estimate.ItemId);
                }
            }
        }

        return result;
    }

    private async Task<DateOnly> GetTodayAsync()
        => DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);
}
