using System.Globalization;
using CrestApps.Core;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.Agreements.Invoicing.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Proposals.Indexes;
using CrestApps.OrchardCore.Proposals.Models;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Signatures.Services;
using CrestApps.OrchardCore.Waivers.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Settings;
using YesSql;

namespace CrestApps.OrchardCore.Proposals.Services;

/// <summary>
/// Turns a signed proposal into its agreement and its first invoice. Every step runs in a unit of work of its own, looks
/// first whether it was done already, and is saved before the next, so that running it again finishes what is left.
/// </summary>
internal sealed class ProposalConversionService : IProposalConversionService
{
    private const int BatchSize = 50;
    private const int MaxEmailAttempts = 5;

    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan _longestDelay = TimeSpan.FromHours(6);

    private readonly ProposalScopes _scopes;
    private readonly IDistributedLock _distributedLock;
    private readonly ISiteService _siteService;
    private readonly IClock _clock;
    private readonly ILogger _logger;
    internal readonly IStringLocalizer S;

    public ProposalConversionService(
        ProposalScopes scopes,
        IDistributedLock distributedLock,
        ISiteService siteService,
        IClock clock,
        ILogger<ProposalConversionService> logger,
        IStringLocalizer<ProposalConversionService> stringLocalizer)
    {
        _scopes = scopes;
        _distributedLock = distributedLock;
        _siteService = siteService;
        _clock = clock;
        _logger = logger;
        S = stringLocalizer;
    }

    public Task<ProposalConversionResult> ConvertAsync(string estimateId, CancellationToken cancellationToken = default)
        // Once begun it goes on when the client closes the page.
        => RunLockedAsync(estimateId, () => ConvertLockedAsync(estimateId, cancellationToken));

    public Task<ProposalConversionResult> CloseAsync(string estimateId, string reason, string userId, CancellationToken cancellationToken = default)
    {
        reason = reason?.Trim();

        if (string.IsNullOrEmpty(reason) || reason.Length > ProposalsConstants.MaxReasonLength)
        {
            return Task.FromResult(new ProposalConversionResult { Error = S["Say why the proposal is closed, in at most {0} characters.", ProposalsConstants.MaxReasonLength] });
        }

        // Under the lock of the conversion: it is closed, or it is converted, never both.
        return RunLockedAsync(estimateId, async () =>
        {
            var noted = await NoteClosingAsync(estimateId, reason, userId, cancellationToken);

            return noted.Error is null ? await FinishClosingAsync(noted) : noted;
        });
    }

    private async Task<ProposalConversionResult> RunLockedAsync(string estimateId, Func<Task<ProposalConversionResult>> run)
    {
        ArgumentException.ThrowIfNullOrEmpty(estimateId);

        var (locker, locked) = await _distributedLock.TryAcquireLockAsync("Proposals:Convert:" + estimateId, _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return new ProposalConversionResult { Error = S["This proposal is being converted right now. Look again in a moment."] };
        }

        await using (locker)
        {
            try
            {
                return await run();
            }
            catch (TimeoutException exception)
            {
                _logger.LogWarning(exception, "The proposal '{EstimateId}' was being changed while it was converted; it is tried again.", estimateId.SanitizeLogValue());

                return new ProposalConversionResult { Error = S["This proposal is being changed right now. Look again in a moment."] };
            }
        }
    }

    /// <summary>
    /// Whether nothing was made of a signed proposal yet that still counts, as far as the proposal itself and its invoices
    /// tell. An invoice that was voided or deleted doesn't.
    /// </summary>
    public static async Task<bool> CanCloseAsync(Estimate estimate, IInvoiceManager invoices, CancellationToken cancellationToken)
        => estimate.GetProposalConversion() is null or { ConvertedUtc: null, ClosedUtc: null, AgreementId: null }
            && estimate.Status is EstimateStatus.Sent or EstimateStatus.Accepted or EstimateStatus.Invoiced
            && !estimate.Conversions.Any(conversion => conversion.Status == EstimateConversionStatus.Done)
            && !await invoices.HasInvoiceAsync(estimate, cancellationToken);

    public async Task<int> ConvertDueAsync(CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;
        var due = await _scopes.RunAsync(async services =>
        {
            var found = await ProposalScopes.Get<ISession>(services)
                .QueryIndex<ProposalIndex>(index => index.NextAttemptUtc != null && index.NextAttemptUtc <= now, collection: InvoicingConstants.CollectionName)
                .OrderBy(index => index.NextAttemptUtc)
                .Take(BatchSize)
                .ListAsync(cancellationToken);

            return found.Select(index => index.ItemId).ToArray();
        });
        var converted = 0;

        foreach (var estimateId in due)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                if ((await ConvertAsync(estimateId, cancellationToken)).IsConverted)
                {
                    converted++;
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // One that can't even be begun doesn't keep the others waiting, now or the next time.
                _logger.LogError(exception, "The signed proposal '{EstimateId}' could not be converted; it is tried again later.", estimateId.SanitizeLogValue());

                await PostponeAsync(estimateId);
            }
        }

        return converted;
    }

    private async Task PostponeAsync(string estimateId)
    {
        try
        {
            await SaveAsync(estimateId, conversion =>
            {
                conversion.Attempts++;
                conversion.NextAttemptUtc = _clock.UtcNow + DelayAfter(conversion.Attempts);
                conversion.Error = S["Something went wrong. It is tried again by itself; the log says more."];
            });
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogError(exception, "The next try of the signed proposal '{EstimateId}' could not be planned.", estimateId.SanitizeLogValue());
        }
    }

    // Written down before anything else changes, so that a crash after it is finished by the background task.
    private Task<ProposalConversionResult> NoteClosingAsync(string estimateId, string reason, string userId, CancellationToken cancellationToken)
        => ChangeAsync(estimateId, async (services, estimate) =>
        {
            var conversion = estimate?.GetProposalConversion();

            // Signed, and the conversion didn't begin yet, as after a crash.
            if (conversion is null
                && estimate?.GetProposalOffer() is not null
                && await ProposalSignatures.FindSignedAsync(estimate, ProposalScopes.Get<ISignatureRequestService>(services), cancellationToken) is not null)
            {
                conversion = new ProposalConversion { RequestedUtc = _clock.UtcNow };
            }

            var result = new ProposalConversionResult { Estimate = estimate, Conversion = conversion };

            if (conversion is null)
            {
                result.Error = S["Only a proposal the client signed is closed this way."];

                return (result, false);
            }

            if (conversion.ClosedUtc is not null)
            {
                return (result, false);
            }

            // A renewal is saved before the proposal is accepted, so its agreement can be there and nothing here says so yet.
            if (!await CanCloseAsync(estimate, ProposalScopes.Get<IInvoiceManager>(services), cancellationToken) ||
                estimate.GetProposalOffer()?.AgreementId is { Length: > 0 } agreementId &&
                await ProposalScopes.Get<IAgreementManager>(services).FindByIdAsync(agreementId, cancellationToken) is not null)
            {
                result.Error = S["Something was made of this proposal already, so it can't be closed. Finish its conversion, or, when only an invoice was made, void or delete that invoice first."];

                return (result, false);
            }

            conversion.ClosedUtc = _clock.UtcNow;
            conversion.ClosedReason = reason;
            conversion.ClosedByUserId = userId;
            conversion.WaitsForClient = false;
            conversion.Error = null;
            conversion.Attempts = 0;
            conversion.NextAttemptUtc = _clock.UtcNow + DelayAfter(1);
            estimate.Put(conversion);

            return (result, true);
        });

    // The estimate is canceled, which frees what it held, and the client is told. Both are safe to do again.
    private async Task<ProposalConversionResult> FinishClosingAsync(ProposalConversionResult noted)
    {
        if (noted.Conversion.IsDone())
        {
            return noted;
        }

        var estimateId = noted.Estimate.ItemId;
        var canceled = await _scopes.RunAsync(services => ProposalScopes.Get<IEstimateCommandService>(services).CancelAsync(estimateId, noted.Conversion.ClosedReason));

        if (!canceled.Succeeded)
        {
            var error = string.Join(" ", canceled.Errors);

            return await SaveAsync(estimateId, conversion => conversion.Error = error, error);
        }

        var told = await _scopes.RunAsync(async services => await ProposalScopes.Get<ProposalClosedEmail>(services).SendAsync(await FindAsync(services, estimateId)));

        return await SaveAsync(estimateId, conversion =>
        {
            conversion.Error = null;

            if (told == true)
            {
                conversion.ClientToldUtc = _clock.UtcNow;
            }

            // An e-mail that failed is tried again a few times. After that, staff see that the client wasn't told.
            if (told != false || conversion.Attempts >= MaxEmailAttempts)
            {
                conversion.AnnouncedUtc = _clock.UtcNow;
            }
        });
    }

    private async Task<ProposalConversionResult> ConvertLockedAsync(string estimateId, CancellationToken cancellationToken)
    {
        var begun = await BeginAsync(estimateId, cancellationToken);

        if (!begun.MustGoOn)
        {
            return begun.Result;
        }

        if (begun.Result.Conversion.ClosedUtc is not null)
        {
            return await FinishClosingAsync(begun.Result);
        }

        string error;

        try
        {
            error = begun.Result.Conversion.ConvertedUtc is null
                ? await RunStepsAsync(estimateId, begun.Signature)
                : null;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The next attempt is planned already, so nothing is lost here but this one.
            _logger.LogError(exception, "The signed proposal '{EstimateId}' could not be converted; it is tried again.", estimateId.SanitizeLogValue());

            error = S["Something went wrong. It is tried again by itself; the log says more."];
        }

        if (error is not null)
        {
            return await SaveAsync(estimateId, conversion => conversion.Error = error, error);
        }

        var result = begun.Result.Conversion.ConvertedUtc is null
            ? await SaveAsync(estimateId, conversion =>
            {
                conversion.Error = null;
                conversion.ConvertedUtc = _clock.UtcNow;
            })
            : begun.Result;

        return await AnnounceAsync(result);
    }

    private sealed record Begun(ProposalConversionResult Result, AssentEvidence Signature, bool MustGoOn);

    // Notes that the proposal is being converted, and when to try again, before anything is made: a crash after this is
    // picked up by the background task.
    private Task<Begun> BeginAsync(string estimateId, CancellationToken cancellationToken)
        => ChangeAsync(estimateId, async (services, estimate) =>
        {
            var offer = estimate?.GetProposalOffer();

            if (offer is null)
            {
                return (new Begun(new ProposalConversionResult { Estimate = estimate, Error = S["This isn't a proposal that was sent."] }, null, false), false);
            }

            var conversion = estimate.GetProposalConversion();
            var result = new ProposalConversionResult { Estimate = estimate, Conversion = conversion };

            if (conversion?.IsDone() == true)
            {
                return (new Begun(result, null, false), false);
            }

            var requests = ProposalScopes.Get<ISignatureRequestService>(services);
            var signing = estimate.GetProposalSigning();
            var request = await ProposalSignatures.FindSignedAsync(estimate, requests, cancellationToken);

            if (request is null && conversion is not { ConvertedUtc: not null } and not { ClosedUtc: not null })
            {
                return (new Begun(result, null, false), false);
            }

            var now = _clock.UtcNow;

            conversion ??= new ProposalConversion { RequestedUtc = now };
            result.Conversion = conversion;
            conversion.Attempts++;
            conversion.WaitsForClient = false;
            conversion.NextAttemptUtc = now + DelayAfter(conversion.Attempts);

            var goesOn = true;

            // What was converted before is only announced, and what was closed only finished.
            if (conversion.ConvertedUtc is null && conversion.ClosedUtc is null)
            {
                if (!ProposalSignatures.IsSignatureOf(request, estimate, offer))
                {
                    _logger.LogError("The proposal '{EstimateId}' isn't what its client signed, so nothing is made from it.", estimateId.SanitizeLogValue());

                    result.Error = conversion.Error = S["This proposal isn't exactly what the client signed, so nothing was made from it. Compare it with the signed copy, and send a new proposal."];
                    goesOn = false;
                }
                else if (!await ProposalSignatures.HasWaiverAsync(estimate, offer, await requests.FindAsync(signing?.WaiverRequestId, cancellationToken), ProposalScopes.Get<IWaiverComplianceService>(services), cancellationToken))
                {
                    conversion.WaitsForClient = true;
                    conversion.Error = null;
                    goesOn = false;
                }
            }

            estimate.Put(conversion);

            return (new Begun(result, request?.Evidence, goesOn), true);
        });

    /// <summary>
    /// Makes everything the proposal says, step by step.
    /// </summary>
    /// <returns>What stopped it, or <see langword="null"/>.</returns>
    private async Task<string> RunStepsAsync(string estimateId, AssentEvidence signature)
    {
        var (offer, renewedUtc) = await _scopes.RunAsync(async services =>
        {
            var estimate = await FindAsync(services, estimateId);

            return (estimate.GetProposalOffer(), estimate.GetProposalConversion()?.RenewedUtc);
        });

        // Renewed by an attempt that stopped later, and deleted since. It isn't made again.
        var isDeleted = renewedUtc is not null
            && await _scopes.RunAsync(async services => await ProposalScopes.Get<IAgreementManager>(services).FindByIdAsync(offer.AgreementId) is null);

        if (offer.RenewsAgreementId is not null && !isDeleted)
        {
            // Before the proposal is accepted: the agreement it renews may have been renewed or canceled by hand meanwhile.
            var renewed = await _scopes.RunForSiteAsync(async services => await ProposalScopes.Get<IAgreementRenewalService>(services)
                .RenewWithAsync(offer.RenewsAgreementId, ProposalAgreements.Read(offer, await GetDayAsync(signature), signature.SignedUtc)));

            if (!renewed.Succeeded)
            {
                return string.Join(" ", renewed.Errors);
            }

            isDeleted = renewed.Created is null;

            if (renewedUtc is null)
            {
                await SaveAsync(estimateId, conversion => conversion.RenewedUtc = _clock.UtcNow);
            }
        }

        var accepted = await _scopes.RunForSiteAsync(services => ProposalScopes.Get<IEstimateCommandService>(services)
            .AcceptAsync(estimateId, new EstimateAcceptanceRequest { Evidence = signature }));

        if (!accepted.Succeeded)
        {
            return string.Join(" ", accepted.Errors);
        }

        if (offer.AgreementJson is not null)
        {
            var problem = isDeleted
                ? await FinishWithoutBillingAsync(estimateId, offer, null)
                : await MakeAgreementAsync(estimateId, offer);

            if (problem is not null)
            {
                return problem;
            }
        }

        await SaveInvoiceAsync(estimateId, offer);

        return null;
    }

    private async Task<string> MakeAgreementAsync(string estimateId, ProposalOffer offer)
    {
        // The estimate names what its section became, and the target gives back the agreement when it is there already.
        var made = await _scopes.RunForSiteAsync(services => ProposalScopes.Get<IEstimateCommandService>(services)
            .ConvertSectionAsync(estimateId, offer.SectionId, ProposalAgreementTarget.TargetName));

        if (!made.Succeeded)
        {
            return string.Join(" ", made.Errors);
        }

        if (made.Conversion is not { Status: EstimateConversionStatus.Done } || !string.Equals(made.Conversion.TargetRef, ProposalAgreementTarget.RefOf(offer.AgreementId), StringComparison.Ordinal))
        {
            return made.Conversion?.Error ?? S["The agreement could not be made."];
        }

        await SaveAsync(estimateId, conversion => conversion.AgreementId = offer.AgreementId);

        var activated = await _scopes.RunForSiteAsync(async services =>
        {
            var agreement = await ProposalScopes.Get<IAgreementManager>(services).FindByIdAsync(offer.AgreementId);

            // Suspended or canceled by hand since: that stands.
            return agreement?.Status is AgreementStatus.Draft or AgreementStatus.PendingSignature
                ? await ProposalScopes.Get<IAgreementLifecycleService>(services).ApplyAsync(offer.AgreementId, AgreementAction.Activate)
                : new AgreementCommandResult { Agreement = agreement };
        });

        if (!activated.Succeeded)
        {
            return string.Join(" ", activated.Errors);
        }

        if (activated.Agreement?.Status == AgreementStatus.Active)
        {
            var billing = await _scopes.RunForSiteAsync(services => ProposalScopes.Get<IAgreementBillingService>(services).StartAsync(offer.AgreementId));

            if (!billing.Succeeded)
            {
                return string.Join(" ", billing.Errors);
            }
        }

        // The billing of a renewal is prepared when it is saved, so what counts is whether anything was billed.
        var isBilled = activated.Agreement?.Status == AgreementStatus.Active
            || activated.Agreement is not null && await _scopes.RunAsync(async services => await ProposalScopes.Get<IAgreementBillingService>(services).FindAsync(offer.AgreementId) is { Charges.Count: > 0 });

        if (!isBilled)
        {
            return await FinishWithoutBillingAsync(estimateId, offer, activated.Agreement);
        }

        await SaveAsync(estimateId, conversion => conversion.AgreementProblem = null);

        return null;
    }

    // What staff did to the agreement stands, and trying again wouldn't change it. So the rest is made, and the proposal
    // says why nothing is billed.
    private async Task<string> FinishWithoutBillingAsync(string estimateId, ProposalOffer offer, Agreement agreement)
    {
        await SaveAsync(estimateId, conversion =>
        {
            conversion.AgreementId = offer.AgreementId;
            conversion.AgreementProblem = SayWhyItIsNotBilled(agreement);
        });

        return null;
    }

    private string SayWhyItIsNotBilled(Agreement agreement)
        => agreement?.Status switch
        {
            null => S["The agreement was deleted, so nothing is billed for it. Send a new proposal if the client still wants it."],
            AgreementStatus.Paused => S["The agreement was suspended before its billing started. The billing starts by itself once the agreement is active again."],
            _ => S["The agreement was no longer in force before its billing started, so nothing is billed for it."],
        };

    // The invoice was made with the acceptance. What can't be right about it stops nothing else: it stays a draft, and the
    // proposal's page says why.
    private async Task SaveInvoiceAsync(string estimateId, ProposalOffer offer)
    {
        if (offer.FirstInvoiceTotal is not { } promised)
        {
            return;
        }

        var (invoiceId, problem) = await _scopes.RunAsync<(string, string)>(async services =>
        {
            var estimate = await FindAsync(services, estimateId);
            var kind = estimate.OnAcceptance == EstimateConversion.Deposit ? InvoiceKind.Prepayment : InvoiceKind.Standard;
            var invoices = ProposalScopes.Get<IInvoiceManager>(services);
            Invoice invoice = null;

            foreach (var id in estimate.InvoiceIds)
            {
                if (await invoices.FindByIdAsync(id) is { } found && found.Kind == kind)
                {
                    invoice = found;

                    break;
                }
            }

            if (invoice is null)
            {
                return (null, S["The first invoice wasn't made. Make it from this page."]);
            }

            if (invoice.Status != InvoiceStatus.Draft)
            {
                return (invoice.ItemId, null);
            }

            var total = invoice.Totals?.Total ?? 0m;

            if (total != promised)
            {
                return (invoice.ItemId, S["The first invoice comes to {0}, and the client signed {1}. Check its taxes and deductions before you issue it.", ProposalSummary.Money(total, invoice.Currency), ProposalSummary.Money(promised, invoice.Currency)]);
            }

            if (!offer.IssueFirstInvoice)
            {
                return (invoice.ItemId, null);
            }

            var issued = await ProposalScopes.Get<IInvoiceCommandService>(services).IssueAsync(invoice.ItemId);

            return (invoice.ItemId, issued.Succeeded ? null : string.Join(" ", issued.Errors));
        });

        await SaveAsync(estimateId, conversion =>
        {
            conversion.InvoiceId = invoiceId;
            conversion.InvoiceProblem = problem;
        });
    }

    // Told at least once: a crash in between tells them again.
    private async Task<ProposalConversionResult> AnnounceAsync(ProposalConversionResult result)
    {
        var told = await _scopes.RunAsync(async services =>
        {
            var all = true;
            var estimate = await FindAsync(services, result.Estimate.ItemId);

            foreach (var observer in services.GetServices<IProposalObserver>())
            {
                try
                {
                    await observer.ConvertedAsync(estimate, estimate.GetProposalConversion());
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    all = false;
                    _logger.LogError(exception, "The observer '{Observer}' failed on the converted proposal '{EstimateId}'; it is told again.", observer.GetType().FullName, estimate.ItemId.SanitizeLogValue());
                }
            }

            return all;
        });

        return told ? await SaveAsync(result.Estimate.ItemId, conversion => conversion.AnnouncedUtc = _clock.UtcNow) : result;
    }

    private Task<ProposalConversionResult> SaveAsync(string estimateId, Action<ProposalConversion> change, string error = null)
        => ChangeAsync(estimateId, (_, estimate) =>
        {
            var conversion = estimate.GetProposalConversion();

            change(conversion);
            estimate.Put(conversion);

            return Task.FromResult((new ProposalConversionResult { Estimate = estimate, Conversion = conversion, Error = error }, true));
        });

    // Changes the estimate under the lock every other change of it takes.
    private async Task<T> ChangeAsync<T>(string estimateId, Func<IServiceProvider, Estimate, Task<(T Result, bool Changed)>> change)
    {
        var (locker, locked) = await EstimateLocks.TryAcquireAsync(_distributedLock, estimateId);

        if (!locked)
        {
            throw new TimeoutException(string.Create(CultureInfo.InvariantCulture, $"The estimate '{estimateId}' is being changed by someone else."));
        }

        await using (locker)
        {
            return await _scopes.RunAsync(async services =>
            {
                var estimate = await FindAsync(services, estimateId);
                var (result, changed) = await change(services, estimate);

                if (changed)
                {
                    await ProposalScopes.Get<IEstimateStore>(services).UpdateAsync(estimate);
                    await ProposalScopes.Get<ISession>(services).SaveChangesAsync();
                }

                return result;
            });
        }
    }

    private static async Task<Estimate> FindAsync(IServiceProvider services, string estimateId)
        => await ProposalScopes.Get<IEstimateStore>(services).FindByIdAsync(estimateId);

    // The day the client signed, where the site is.
    private async Task<DateOnly> GetDayAsync(AssentEvidence signature)
        => await ProposalDays.OfAsync(_siteService, _clock, signature.SignedUtc);

    // Two minutes, then twice as long each time, up to six hours.
    internal static TimeSpan DelayAfter(int attempts)
        => attempts >= 9 ? _longestDelay : TimeSpan.FromMinutes(Math.Pow(2, Math.Max(attempts, 1)));
}
