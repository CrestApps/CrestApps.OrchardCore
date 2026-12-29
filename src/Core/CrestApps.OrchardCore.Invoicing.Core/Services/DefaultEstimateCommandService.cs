using System.Globalization;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Numbering;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Signatures.Core.Services;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Signatures.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Settings;
using System.Security.Claims;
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
    private readonly IInvoiceManager _invoices;
    private readonly IDocumentCalculator _calculator;
    private readonly IEnumerable<IEstimateLinePricer> _pricers;
    private readonly IEstimateMarginService _margins;
    private readonly INumberSeries _numberSeries;
    private readonly IDistributedLock _distributedLock;
    private readonly ISession _session;
    private readonly ISiteService _siteService;
    private readonly ILocalClock _localClock;
    private readonly IClock _clock;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    public DefaultEstimateCommandService(
        IEstimateStore store,
        IEstimateManager estimates,
        IInvoiceManager invoices,
        IDocumentCalculator calculator,
        IEnumerable<IEstimateLinePricer> pricers,
        IEstimateMarginService margins,
        INumberSeries numberSeries,
        IDistributedLock distributedLock,
        ISession session,
        ISiteService siteService,
        ILocalClock localClock,
        IClock clock,
        IHttpContextAccessor httpContextAccessor,
        IServiceProvider serviceProvider,
        ILogger<DefaultEstimateCommandService> logger,
        IStringLocalizer<DefaultEstimateCommandService> stringLocalizer)
    {
        _store = store;
        _estimates = estimates;
        _invoices = invoices;
        _calculator = calculator;
        _pricers = pricers;
        _margins = margins;
        _numberSeries = numberSeries;
        _distributedLock = distributedLock;
        _session = session;
        _siteService = siteService;
        _localClock = localClock;
        _clock = clock;
        _httpContextAccessor = httpContextAccessor;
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

            var settings = await GetSettingsAsync();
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

            await EstimateCalculation.ApplyAsync(_calculator, _pricers, estimate, settings, today, cancellationToken);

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

            AddHistory(estimate, DocumentEventKinds.Sent, S["Sent as {0}, valid until {1:d}.", number, estimate.ExpiryDate.Value.ToDateTime(TimeOnly.MinValue)].Value);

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

            AddHistory(estimate, DocumentEventKinds.Accepted, S["Accepted by {0}.", name].Value, actorName: name);

            Invoice invoice = null;

            // The sections that become an order right after this are paid with it, so the invoice made now leaves them out.
            var toOrder = EstimateOrders.GetOrderedOnAcceptance(estimate);

            // An offer of recurring lines alone has nothing to invoice once.
            if (estimate.OnAcceptance == EstimateConversion.Deposit || estimate.OnAcceptance == EstimateConversion.Full && HasOneTimeAmount(estimate, toOrder))
            {
                invoice = await ConvertCoreAsync(estimate, estimate.OnAcceptance, toOrder, result, cancellationToken);
            }
            else if (estimate.OnAcceptance == EstimateConversion.Full && toOrder.Count > 0)
            {
                AddHistory(estimate, DocumentEventKinds.Note, S["No invoice was made, because all that is billed once becomes an order: {0}.", string.Join(", ", toOrder.Select(TitleOf))].Value + DescribeFeesOutsideOrders(estimate));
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

            AddHistory(estimate, DocumentEventKinds.Note, chosen.Count == 0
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

        await EstimateCalculation.ApplyAsync(_calculator, estimate, await GetSettingsAsync(), estimate.IssueDate, cancellationToken);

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

            AddHistory(estimate, DocumentEventKinds.Declined, estimate.DeclineReason is null ? S["Declined by the customer."].Value : S["Declined by the customer: {0}", estimate.DeclineReason].Value);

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

            if (estimate.Status == EstimateStatus.Invoiced && await _invoices.HasInvoiceAsync(estimate, cancellationToken))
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

            AddHistory(estimate, DocumentEventKinds.Canceled, string.IsNullOrWhiteSpace(reason) ? S["Canceled."].Value : S["Canceled: {0}", reason.Trim()].Value);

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
            revision.BillTo = CopyParty(estimate.BillTo);
            revision.Currency = estimate.Currency;
            revision.PricesIncludeTax = estimate.PricesIncludeTax;
            revision.Lines = [.. estimate.Lines.Select(line => CopyLine(line, keepId: true))];
            revision.Charges = [.. estimate.Charges.Select(CopyCharge)];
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

            AddHistory(revision, DocumentEventKinds.Created, S["Revision {0} of {1}.", revision.Revision, revision.BaseNumber].Value);

            foreach (var handler in _serviceProvider.GetServices<IEstimateLifecycleHandler>())
            {
                await handler.RevisingAsync(estimate, revision, cancellationToken);
            }

            // The draft shows what it comes to before anyone saves it again.
            await EstimateCalculation.ApplyAsync(_calculator, _pricers, revision, await GetSettingsAsync(), issueDate: null, cancellationToken);
            await _estimates.CreateAsync(revision);

            estimate.Status = EstimateStatus.Canceled;
            estimate.ReplacedById = revision.ItemId;
            estimate.ClosedUtc = _clock.UtcNow;

            AddHistory(estimate, DocumentEventKinds.Canceled, S["Replaced by revision {0}.", revision.Revision].Value);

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

            if (conversion == EstimateConversion.Full && !HasOneTimeAmount(estimate, ordered))
            {
                result.Fail(ordered.Count == 0
                    ? S["This estimate has only recurring lines, so there is nothing to invoice once."].Value
                    : S["Nothing is left to invoice, because all that is billed once is on an order already: {0}.", await DescribeOrdersAsync(estimate, ordered, cancellationToken)].Value + DescribeFeesOutsideOrders(estimate));

                return null;
            }

            if (conversion == EstimateConversion.Full &&
                (await GetInvoicedPercentsAsync(estimate, cancellationToken)).Values.Any(percent => percent > 0m) &&
                !await HasFullInvoiceAsync(estimate, cancellationToken))
            {
                result.Fail(S["Part of this estimate was invoiced already. Invoice the rest in part, with the percent left of each line."]);

                return null;
            }

            var invoice = await ConvertCoreAsync(estimate, conversion, ordered, result, cancellationToken);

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

            var invoiced = await GetInvoicedPercentsAsync(estimate, cancellationToken);
            var ordered = EstimateOrders.GetOrdered(estimate);

            if (ordered.Any(section => section.Lines.Any(line => chosen.ContainsKey(line.Id))))
            {
                result.Fail(S["What is on an order already isn't invoiced too: {0}.", await DescribeOrdersAsync(estimate, ordered, cancellationToken)]);

                return null;
            }

            var settings = await GetSettingsAsync();
            var invoice = await _invoices.NewAsync(cancellationToken: cancellationToken);

            invoice.BillTo = CopyParty(estimate.BillTo);
            invoice.Currency = estimate.Currency;
            invoice.PricesIncludeTax = estimate.PricesIncludeTax;
            invoice.PurchaseOrderNumber = estimate.PurchaseOrderNumber;
            invoice.Reference = estimate.Number;
            invoice.SourceType = InvoicingConstants.EstimateReferenceType;
            invoice.SourceId = estimate.ItemId;
            invoice.PaymentTermId = settings.DefaultPaymentTermId;
            invoice.AllowPartialPayment = settings.AllowPartialPayment;
            invoice.Terms = estimate.Terms;
            invoice.Footer = estimate.Footer;

            foreach (var line in EstimateSections.OneTimeLines(estimate).Where(line => line.HasAmount))
            {
                if (!chosen.TryGetValue(line.Id, out var percent))
                {
                    continue;
                }

                var before = invoiced.GetValueOrDefault(line.Id);

                if (percent > 100m || before + percent > 100m)
                {
                    result.Fail(S["\"{0}\" is {1}% invoiced already, so {2}% more would bill more than all of it.", line.Name, before.ToString("0.##", CultureInfo.CurrentCulture), percent.ToString("0.##", CultureInfo.CurrentCulture)]);

                    continue;
                }

                var share = percent / 100m;
                var copy = CopyLine(line, keepId: false);

                copy.Quantity = Math.Round(line.Quantity * share, 6, MidpointRounding.AwayFromZero);
                copy.DiscountAmount = line.DiscountAmount is { } discount ? Math.Round(discount * share, 2, MidpointRounding.AwayFromZero) : null;
                copy.Name = S["{0} ({1}%)", line.Name, percent.ToString("0.##", CultureInfo.CurrentCulture)].Value;
                invoice.Lines.Add(copy);
            }

            if (!result.Succeeded)
            {
                return null;
            }

            if (invoice.Lines.Count == 0)
            {
                result.Fail(S["None of the lines chosen can be invoiced."]);

                return null;
            }

            invoice.Charges = [.. EstimateOrders.GetCharges(estimate, line => (invoiced.GetValueOrDefault(line.Id), invoiced.GetValueOrDefault(line.Id) + chosen.GetValueOrDefault(line.Id)), withFees: false)];

            await InvoiceCalculation.ApplyAsync(_calculator, invoice, settings, issueDate: null, cancellationToken);

            var validation = await _invoices.ValidateAsync(invoice, cancellationToken);

            if (!validation.Succeeded)
            {
                foreach (var error in validation.Errors)
                {
                    result.Fail(error.ErrorMessage);
                }

                return null;
            }

            await _invoices.CreateAsync(invoice, cancellationToken);

            estimate.InvoiceIds.Add(invoice.ItemId);

            // Fully invoiced once every billable line reaches 100%.
            var billable = EstimateOrders.GetLinesToInvoice(estimate, ordered).Where(line => line.HasAmount).ToList();

            if (billable.All(line => invoiced.GetValueOrDefault(line.Id) + chosen.GetValueOrDefault(line.Id) >= 100m))
            {
                estimate.Status = EstimateStatus.Invoiced;
            }

            AddHistory(estimate, DocumentEventKinds.Converted, S["Part of it was put on a draft invoice."].Value);

            result.Invoice = invoice;

            return observer => observer.ConvertedAsync(estimate, invoice, cancellationToken);
        }, cancellationToken);

    /// <inheritdoc/>
    public async Task<IReadOnlyDictionary<string, decimal>> GetInvoicedPercentsAsync(string estimateId, CancellationToken cancellationToken = default)
    {
        var estimate = string.IsNullOrEmpty(estimateId) ? null : await _store.FindByIdAsync(estimateId, cancellationToken);

        return estimate is null ? new Dictionary<string, decimal>() : await GetInvoicedPercentsAsync(estimate, cancellationToken);
    }

    // The share of each line its invoices that are not void bill: each invoice line made from an estimate line names it,
    // and bills its quantity over the estimate line's.
    private async Task<IReadOnlyDictionary<string, decimal>> GetInvoicedPercentsAsync(Estimate estimate, CancellationToken cancellationToken)
    {
        var quantities = estimate.Lines.Where(line => line.Quantity != 0m).ToDictionary(line => line.Id, line => line.Quantity, StringComparer.Ordinal);
        var percents = new Dictionary<string, decimal>(StringComparer.Ordinal);

        foreach (var invoiceId in estimate.InvoiceIds)
        {
            if (await _invoices.FindByIdAsync(invoiceId, cancellationToken) is not { Kind: InvoiceKind.Standard } invoice || invoice.Status == InvoiceStatus.Void)
            {
                continue;
            }

            foreach (var line in invoice.Lines.Where(line => string.Equals(line.SourceType, InvoicingConstants.EstimateReferenceType, StringComparison.Ordinal) && line.SourceId is not null))
            {
                if (quantities.TryGetValue(line.SourceId, out var quantity))
                {
                    percents[line.SourceId] = percents.GetValueOrDefault(line.SourceId) + Math.Round(line.Quantity / quantity * 100m, 4);
                }
            }
        }

        return percents;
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

                AddHistory(estimate, DocumentEventKinds.Expired, S["Expired unanswered after {0:d}.", expiry.ToDateTime(TimeOnly.MinValue)].Value);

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

            var settings = await GetSettingsAsync();

            estimate.Currency = string.IsNullOrWhiteSpace(estimate.Currency) ? settings.DefaultCurrency : estimate.Currency.Trim().ToUpperInvariant();

            await EstimateCalculation.ApplyAsync(_calculator, _pricers, estimate, settings, estimate.IssueDate ?? await GetTodayAsync(), cancellationToken);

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

            AddHistory(estimate, DocumentEventKinds.Submitted, S["Submitted for approval. {0}", string.Join(" ", margin.Reasons)].Value);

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

            AddHistory(estimate, approve ? DocumentEventKinds.Approved : DocumentEventKinds.Rejected, approve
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

            AddHistory(estimate, DocumentEventKinds.Note, string.IsNullOrWhiteSpace(reason)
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

            var title = TitleOf(section);
            var refusal = EstimateOrders.IsOrder(target.Name) ? await RefuseOrderAsync(estimate, section, cancellationToken) : null;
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

                AddHistory(estimate, DocumentEventKinds.Note, S["Section {0}: {1}", title, record.Error].Value);

                return null;
            }

            record.Status = EstimateConversionStatus.Done;
            record.TargetRef = made;
            record.Error = null;

            // With the order made, all of the estimate can be on an order or an invoice.
            if (EstimateOrders.IsOrder(target.Name) && await IsFullyInvoicedAsync(estimate, cancellationToken))
            {
                estimate.Status = EstimateStatus.Invoiced;
            }

            AddHistory(estimate, DocumentEventKinds.Converted, EstimateOrders.IsOrder(target.Name)
                ? S["Section {0} became an order, so no invoice of this estimate bills it.", await DescribeOrdersAsync(estimate, [section], cancellationToken)].Value
                : S["Section {0} was turned into {1} {2}.", title, target.Name, made].Value);

            return observer => observer.SectionConvertedAsync(estimate, record, cancellationToken);
        }, cancellationToken);

    // Approved, and the offer is still the one approved.
    private static bool IsApproved(Estimate estimate)
        => estimate.MarginApproval is { Status: EstimateApprovalStatus.Approved } approval &&
            string.Equals(approval.OfferHash, EstimateOfferHash.Compute(estimate), StringComparison.Ordinal);

    // Makes the draft invoice of an estimate without the sections left out, which are paid with their order, or returns the
    // one made already.
    private async Task<Invoice> ConvertCoreAsync(Estimate estimate, EstimateConversion conversion, IReadOnlyList<EstimateSection> leftOut, EstimateCommandResult result, CancellationToken cancellationToken)
    {
        var kind = conversion == EstimateConversion.Deposit ? InvoiceKind.Prepayment : InvoiceKind.Standard;

        foreach (var invoiceId in estimate.InvoiceIds)
        {
            if (await _invoices.FindByIdAsync(invoiceId, cancellationToken) is { } made && made.Kind == kind && made.Status != InvoiceStatus.Void)
            {
                result.AlreadyDone = true;

                return made;
            }
        }

        var settings = await GetSettingsAsync();
        var invoice = await _invoices.NewAsync(cancellationToken: cancellationToken);

        invoice.Kind = kind;
        invoice.BillTo = CopyParty(estimate.BillTo);
        invoice.Currency = estimate.Currency;
        invoice.PricesIncludeTax = estimate.PricesIncludeTax;
        invoice.PurchaseOrderNumber = estimate.PurchaseOrderNumber;
        invoice.Reference = estimate.Number;
        invoice.SourceType = InvoicingConstants.EstimateReferenceType;
        invoice.SourceId = estimate.ItemId;
        invoice.PaymentTermId = settings.DefaultPaymentTermId;
        invoice.AllowPartialPayment = settings.AllowPartialPayment;

        if (kind == InvoiceKind.Prepayment)
        {
            var total = estimate.Totals?.Total ?? 0m;
            var amount = estimate.DepositAmount is > 0m ? estimate.DepositAmount.Value
                : estimate.DepositPercent is > 0m ? Math.Round(total * estimate.DepositPercent.Value / 100m, 2, MidpointRounding.AwayFromZero)
                : 0m;

            if (amount <= 0m)
            {
                result.Fail(S["This estimate asks for no deposit."]);

                return null;
            }

            invoice.Lines.Add(new DocumentLine
            {
                Id = IdGenerator.GenerateId(),
                Kind = DocumentLineKind.Deposit,
                Name = S["Deposit on estimate {0}", estimate.Number].Value,
                Quantity = 1m,
                UnitPrice = amount,
                SourceType = InvoicingConstants.EstimateReferenceType,
                SourceId = estimate.ItemId,
            });
        }
        else
        {
            EstimateOrders.Fill(invoice, estimate, leftOut);
            invoice.Notes = estimate.Notes;
            invoice.Terms = estimate.Terms;
            invoice.Footer = estimate.Footer;
        }

        await InvoiceCalculation.ApplyAsync(_calculator, invoice, settings, issueDate: null, cancellationToken);

        if (kind == InvoiceKind.Standard)
        {
            // The deposit paid on the estimate's prepayment invoices is deducted from the final invoice.
            var prepayments = _serviceProvider.GetRequiredService<IInvoicePrepaymentService>();
            var deducted = false;

            foreach (var invoiceId in estimate.InvoiceIds)
            {
                if (await _invoices.FindByIdAsync(invoiceId, cancellationToken) is { Kind: InvoiceKind.Prepayment, Status: InvoiceStatus.Open, AmountPaid: > 0m } prepayment)
                {
                    if (await prepayments.IsDeductedAsync(prepayment, cancellationToken))
                    {
                        AddHistory(estimate, DocumentEventKinds.Note, S["The deposit paid on invoice {0} was taken off another invoice already, so it isn't taken off this one.", prepayment.Number].Value);

                        continue;
                    }

                    deducted |= InvoicePrepayments.AddDeduction(invoice, prepayment, S);
                }
            }

            if (deducted)
            {
                await InvoiceCalculation.ApplyAsync(_calculator, invoice, settings, issueDate: null, cancellationToken);
            }

            await DeductCreditsAsync(estimate, invoice, settings, cancellationToken);
        }

        var validation = await _invoices.ValidateAsync(invoice, cancellationToken);

        if (!validation.Succeeded)
        {
            foreach (var error in validation.Errors)
            {
                result.Fail(error.ErrorMessage);
            }

            return null;
        }

        await _invoices.CreateAsync(invoice, cancellationToken);

        estimate.InvoiceIds.Add(invoice.ItemId);

        // While a section left out isn't on its order yet, the estimate isn't fully invoiced: if the order can't be made,
        // the section can still be.
        if (kind == InvoiceKind.Standard && leftOut.All(section => EstimateOrders.GetOrdered(estimate).Any(ordered => ordered.Id == section.Id)))
        {
            estimate.Status = EstimateStatus.Invoiced;
        }

        AddHistory(estimate, DocumentEventKinds.Converted, kind == InvoiceKind.Prepayment
            ? S["Its deposit was put on a draft prepayment invoice."].Value
            : leftOut.Count == 0
                ? S["Put on a draft invoice."].Value
                : S["Put on a draft invoice, without what is paid with its order: {0}.", await DescribeOrdersAsync(estimate, leftOut, cancellationToken)].Value);

        return invoice;
    }

    private string TitleOf(EstimateSection section)
        => section.Title ?? S["the main section"].Value;

    // The sections with the order each is on, such as "Hardware (order 1001)"; one that isn't on its order yet by its name.
    private async Task<string> DescribeOrdersAsync(Estimate estimate, IReadOnlyList<EstimateSection> sections, CancellationToken cancellationToken)
    {
        var orders = estimate.Conversions
            .Where(conversion => conversion.Status == EstimateConversionStatus.Done && EstimateOrders.IsOrder(conversion.Target))
            .Select(conversion => (conversion.SectionId, Order: RecordRef.TryParse(conversion.TargetRef, out var order) ? order : default))
            .Where(conversion => !conversion.Order.IsEmpty)
            .ToDictionary(conversion => conversion.SectionId, conversion => conversion.Order, StringComparer.Ordinal);
        var summaries = orders.Count > 0 && _serviceProvider.GetService<IRecordDirectory>() is { } records
            ? await records.GetSummariesAsync([.. orders.Values], cancellationToken)
            : new Dictionary<RecordRef, RecordSummary>();

        return string.Join(", ", sections.Select(section => orders.TryGetValue(section.Id, out var order)
            ? S["{0} (order {1})", TitleOf(section), summaries.TryGetValue(order, out var summary) && !string.IsNullOrWhiteSpace(summary.Title) ? summary.Title : order.Id].Value
            : TitleOf(section)));
    }

    // Shipping and surcharges are the estimate's, not a section's, so an order of its sections doesn't have them.
    private string DescribeFeesOutsideOrders(Estimate estimate)
        => estimate.Charges.Where(charge => charge is { Kind: not DocumentChargeKind.Discount, Amount: not null and not 0m }).Select(charge => charge.Name).ToList() is { Count: > 0 } fees
            ? " " + S["These charges are on no order, so bill them yourself: {0}.", string.Join(", ", fees)].Value
            : string.Empty;

    // Why a section can't become an order: an invoice of the estimate that isn't void bills it already.
    private async Task<string> RefuseOrderAsync(Estimate estimate, EstimateSection section, CancellationToken cancellationToken)
    {
        var lineIds = section.Lines.Where(line => line.HasAmount).Select(line => line.Id).ToHashSet(StringComparer.Ordinal);

        foreach (var invoiceId in estimate.InvoiceIds)
        {
            if (await _invoices.FindByIdAsync(invoiceId, cancellationToken) is { Kind: InvoiceKind.Standard } invoice &&
                invoice.Status != InvoiceStatus.Void &&
                invoice.Lines.Any(line => string.Equals(line.SourceType, InvoicingConstants.EstimateReferenceType, StringComparison.Ordinal) && line.SourceId is not null && lineIds.Contains(line.SourceId)))
            {
                return string.IsNullOrEmpty(invoice.Number)
                    ? S["This section is on a draft invoice of the estimate already, so it can't become an order too. Take its lines off the draft, or delete the draft, first."].Value
                    : S["This section is on invoice {0} already, so it can't become an order too. Void that invoice first.", invoice.Number].Value;
            }
        }

        return null;
    }

    private async Task<bool> IsFullyInvoicedAsync(Estimate estimate, CancellationToken cancellationToken)
    {
        var lines = EstimateOrders.GetLinesToInvoice(estimate, EstimateOrders.GetOrdered(estimate)).Where(line => line.HasAmount).ToList();
        var invoiced = lines.Count == 0 ? null : await GetInvoicedPercentsAsync(estimate, cancellationToken);

        return invoiced is not null && lines.TrueForAll(line => invoiced.GetValueOrDefault(line.Id) >= 100m);
    }

    // Deducts the paid prepayments the offer promised, each at the amount the customer was shown. One that is no longer
    // there to deduct (refunded, or used on another invoice since) is left out and said in the history, for staff to settle.
    private async Task DeductCreditsAsync(Estimate estimate, Invoice invoice, InvoicingSettings settings, CancellationToken cancellationToken)
    {
        if (estimate.PrepaymentCredits is not { Count: > 0 } credits)
        {
            return;
        }

        var available = await _serviceProvider.GetRequiredService<IInvoicePrepaymentService>().ListAvailableAsync(estimate.BillTo?.Party ?? default, estimate.Currency, cancellationToken);

        foreach (var credit in credits)
        {
            var prepayment = available.FirstOrDefault(candidate => string.Equals(candidate.ItemId, credit.InvoiceId, StringComparison.Ordinal));

            if (prepayment is null ||
                prepayment.AmountPaid < credit.Amount ||
                !InvoicePrepayments.AddDeduction(invoice, prepayment, S, credit.Amount))
            {
                AddHistory(estimate, DocumentEventKinds.Note, S["The payment on invoice {0} could not be deducted from the new invoice as the offer says. Check it before you issue the invoice.", credit.InvoiceNumber].Value);

                continue;
            }

            // Each deduction is at most what is left after the one before it.
            await InvoiceCalculation.ApplyAsync(_calculator, invoice, settings, issueDate: null, cancellationToken);
        }
    }

    private static bool HasOneTimeAmount(Estimate estimate, IReadOnlyList<EstimateSection> leftOut)
        => EstimateOrders.GetLinesToInvoice(estimate, leftOut).Any(line => line.HasAmount);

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

    // Whether the whole estimate, without what is on an order, was put on an invoice that is not void (converting again
    // returns it).
    private async Task<bool> HasFullInvoiceAsync(Estimate estimate, CancellationToken cancellationToken)
    {
        var lines = EstimateOrders.GetLinesToInvoice(estimate, EstimateOrders.GetOrdered(estimate));

        foreach (var invoiceId in estimate.InvoiceIds)
        {
            if (await _invoices.FindByIdAsync(invoiceId, cancellationToken) is { Kind: InvoiceKind.Standard } invoice &&
                invoice.Status != InvoiceStatus.Void &&
                invoice.Lines.Count(line => string.Equals(line.SourceType, InvoicingConstants.EstimateReferenceType, StringComparison.Ordinal)) == lines.Count &&
                invoice.Lines.Where(line => string.Equals(line.SourceType, InvoicingConstants.EstimateReferenceType, StringComparison.Ordinal))
                    .All(line => estimate.Lines.FirstOrDefault(source => source.Id == line.SourceId) is { } source && source.Quantity == line.Quantity))
            {
                return true;
            }
        }

        return false;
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

    private void AddHistory(Estimate estimate, string kind, string message, string actorName = null)
    {
        var user = _httpContextAccessor.HttpContext?.User;

        estimate.History.Add(new DocumentEvent
        {
            Id = IdGenerator.GenerateId(),
            Kind = kind,
            CreatedUtc = _clock.UtcNow,
            ActorId = actorName is null ? user?.FindFirstValue(ClaimTypes.NameIdentifier) : null,
            ActorName = actorName ?? user?.Identity?.Name,
            Message = message,
        });
    }

    private static DocumentParty CopyParty(DocumentParty party)
        => party is null ? new DocumentParty() : new DocumentParty
        {
            Party = party.Party,
            Contact = party.Contact,
            ContactOnlyReceives = party.ContactOnlyReceives,
            ShippingAddress = party.ShippingAddress,
            TaxId = party.TaxId,
            TaxTreatment = party.TaxTreatment,
            ExemptionReason = party.ExemptionReason,
            CopyTo = [.. party.CopyTo ?? []],
        };

    internal static DocumentLine CopyLine(DocumentLine line, bool keepId)
        => new()
        {
            Id = keepId ? line.Id : IdGenerator.GenerateId(),
            Kind = keepId || line.Kind != DocumentLineKind.Labor ? line.Kind : DocumentLineKind.Time,
            ProductId = line.ProductId,
            Sku = line.Sku,
            Name = line.Name,
            Description = line.Description,
            Quantity = line.Quantity,
            Unit = line.Unit,
            UnitPrice = line.UnitPrice,
            DiscountPercent = line.DiscountPercent,
            DiscountAmount = line.DiscountAmount,
            TaxCategoryCode = line.TaxCategoryCode,
            Taxes = [.. line.Taxes ?? []],
            TaxTreatment = line.TaxTreatment,
            TaxTreatmentReason = line.TaxTreatmentReason,
            ServiceStart = line.ServiceStart,
            ServiceEnd = line.ServiceEnd,
            SourceType = keepId ? line.SourceType : InvoicingConstants.EstimateReferenceType,
            SourceId = keepId ? line.SourceId : line.Id,

            // A revision keeps what the estimate says of the line; an invoice keeps none of it, and bills labor as time.
            EstimateOptions = keepId ? CopyOptions(line.EstimateOptions) : null,
        };

    // The calculator writes on the charges it is given, so an invoice and its estimate never share one.
    internal static DocumentCharge CopyCharge(DocumentCharge charge)
        => charge is null ? null : new()
        {
            Id = charge.Id,
            Kind = charge.Kind,
            Name = charge.Name,
            Percent = charge.Percent,
            Amount = charge.Amount,
            TaxCategoryCode = charge.TaxCategoryCode,
            Taxes = [.. charge.Taxes ?? []],
            TaxTreatment = charge.TaxTreatment,
            TaxTreatmentReason = charge.TaxTreatmentReason,
            Net = charge.Net,
            TaxAmount = charge.TaxAmount,
        };

    private static EstimateLineOptions CopyOptions(EstimateLineOptions options)
        => options is null ? null : new EstimateLineOptions
        {
            Optional = options.Optional,
            Selected = options.Selected,
            Recurrence = options.Recurrence is null ? null : new EstimateRecurrence { Frequency = options.Recurrence.Frequency, TermMonths = options.Recurrence.TermMonths, IsCounted = options.Recurrence.IsCounted },
            WorkRoleId = options.WorkRoleId,
            TimeStageId = options.TimeStageId,
            RatedUnitPrice = options.RatedUnitPrice,
            RateCardId = options.RateCardId,
            UnitCost = options.UnitCost,
            ConversionTarget = options.ConversionTarget,
        };

    private async Task<DateOnly> GetTodayAsync()
        => DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);

    private async Task<InvoicingSettings> GetSettingsAsync()
        => await _siteService.GetSettingsAsync<InvoicingSettings>();
}
