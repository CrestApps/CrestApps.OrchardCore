using CrestApps.Core;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Proposals.Indexes;
using CrestApps.OrchardCore.Proposals.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Settings;
using YesSql;

namespace CrestApps.OrchardCore.Proposals.Services;

/// <summary>
/// Drafts the proposal that renews an agreement, from what renewing it would make.
/// </summary>
internal sealed class ProposalRenewalService : IProposalRenewalService
{
    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(2);

    // Each try waits for the lock itself.
    private const int MaxTries = 3;

    private readonly ProposalScopes _scopes;
    private readonly IDistributedLock _distributedLock;
    private readonly ISiteService _siteService;
    private readonly IClock _clock;
    private readonly ILogger _logger;
    internal readonly IStringLocalizer S;

    public ProposalRenewalService(
        ProposalScopes scopes,
        IDistributedLock distributedLock,
        ISiteService siteService,
        IClock clock,
        ILogger<ProposalRenewalService> logger,
        IStringLocalizer<ProposalRenewalService> stringLocalizer)
    {
        _scopes = scopes;
        _distributedLock = distributedLock;
        _siteService = siteService;
        _clock = clock;
        _logger = logger;
        S = stringLocalizer;
    }

    public async Task<EstimateCommandResult> CreateAsync(string agreementId, bool isMadeByPolicy = false, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(agreementId);

        EstimateCommandResult result;
        var (locker, locked) = await _distributedLock.TryAcquireLockAsync("Proposals:Renew:" + agreementId, _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return new EstimateCommandResult().Fail(S["The renewal proposal is being made right now. Look again in a moment."]);
        }

        await using (locker)
        {
            result = await _scopes.RunAsync(services => CreateAsync(services, agreementId, isMadeByPolicy, cancellationToken));
        }

        if (isMadeByPolicy && result.Succeeded && !result.AlreadyDone && (await _siteService.GetSettingsAsync<ProposalSettings>()).SendRenewalProposals)
        {
            // It isn't tried again later, so whoever looks after the agreement is told, once, while there is time to send it.
            if (await SendAsync(result.Estimate, cancellationToken) is { } problem)
            {
                _logger.LogWarning("The renewal proposal '{EstimateId}' could not be sent by the site: {Problem}", result.Estimate.ItemId.SanitizeLogValue(), problem.SanitizeLogValue());
                await TellAsync(agreementId, S["the proposal that renews it wasn't sent to the client. {0}", problem], cancellationToken);
            }
        }

        return result;
    }

    // Sends a proposal nobody looked at. Returns what is in the way, or null.
    private async Task<string> SendAsync(Estimate estimate, CancellationToken cancellationToken)
    {
        try
        {
            // Without an address it would be marked as sent, and reach nobody.
            var signer = await _scopes.RunAsync(services => ProposalScopes.Get<ProposalSigners>(services).FindAsync(estimate, estimate.GetProposalTerms(), cancellationToken));

            if (string.IsNullOrEmpty(signer.Email))
            {
                return S["The signer has no e-mail address."];
            }

            EstimateCommandResult sent;
            var tries = 0;

            do
            {
                sent = await _scopes.RunAsync(services => ProposalScopes.Get<EstimateSender>(services).SendAsync(estimate.ItemId, to: null, cancellationToken));
            }
            while (sent.IsBusy && ++tries < MaxTries);

            return sent.Succeeded ? null : string.Join(" ", sent.Errors);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Also a time-out of the e-mail, which is a canceled operation.
            _logger.LogError(exception, "The renewal proposal '{EstimateId}' could not be sent.", estimate.ItemId.SanitizeLogValue());

            return S["Something went wrong while it was sent."];
        }
    }

    // Whoever looks after the agreement is told as they are of a renewal that is refused. An agreement that was renewed or
    // canceled meanwhile needs no proposal.
    private Task TellAsync(string agreementId, string reason, CancellationToken cancellationToken)
        => _scopes.RunAsync(async services =>
        {
            if (await ProposalScopes.Get<IAgreementManager>(services).FindByIdAsync(agreementId, cancellationToken) is not { Status: not AgreementStatus.Canceled, RenewedById: null or "" } agreement)
            {
                return;
            }

            foreach (var observer in services.GetServices<IAgreementObserver>())
            {
                try
                {
                    await observer.OnRenewalFailedAsync(agreement, reason, cancellationToken);
                }
                catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
                {
                    // A time-out doesn't keep it from the others: nobody is told a second time.
                    _logger.LogError(exception, "The observer {Observer} couldn't be told that the agreement '{AgreementId}' wasn't renewed.", observer.GetType().Name, agreement.ItemId.SanitizeLogValue());
                }
            }
        });

    /// <summary>
    /// Finds a proposal that renews an agreement and can still be changed or signed.
    /// </summary>
    public static async Task<Estimate> FindOpenAsync(ISession session, string agreementId, CancellationToken cancellationToken = default)
        => await session.Query<Estimate, ProposalIndex>(index => index.RenewsAgreementId == agreementId && index.IsOpen, collection: InvoicingConstants.CollectionName).FirstOrDefaultAsync(cancellationToken);

    /// <summary>
    /// Finds the renewal proposals of an agreement that can still be signed.
    /// </summary>
    public static async Task<IReadOnlyList<Estimate>> ListOpenAsync(ISession session, string agreementId, CancellationToken cancellationToken = default)
        => [.. await session.Query<Estimate, ProposalIndex>(index => index.RenewsAgreementId == agreementId && index.IsOpen, collection: InvoicingConstants.CollectionName).ListAsync(cancellationToken)];

    /// <summary>
    /// Takes back the renewal proposals of an agreement that was renewed another way, or ended.
    /// </summary>
    public async Task CloseAsync(string agreementId, string renewalId, string reason, CancellationToken cancellationToken = default)
    {
        var open = await _scopes.RunAsync(async services => (await ListOpenAsync(ProposalScopes.Get<ISession>(services), agreementId, cancellationToken))
            // The proposal whose signature renews the agreement right now isn't taken back.
            .Where(estimate => renewalId is null || !string.Equals(estimate.GetProposalOffer()?.AgreementId, renewalId, StringComparison.Ordinal))
            .Select(estimate => estimate.ItemId)
            .ToArray());

        foreach (var estimateId in open)
        {
            var closed = await _scopes.RunAsync(services => ProposalScopes.Get<IEstimateCommandService>(services).CancelAsync(estimateId, reason, cancellationToken));

            if (!closed.Succeeded)
            {
                _logger.LogWarning("The renewal proposal '{EstimateId}' could not be withdrawn: {Errors}", estimateId.SanitizeLogValue(), string.Join(" ", closed.Errors).SanitizeLogValue());
            }
        }
    }

    private async Task<EstimateCommandResult> CreateAsync(IServiceProvider services, string agreementId, bool isMadeByPolicy, CancellationToken cancellationToken)
    {
        var result = new EstimateCommandResult();

        if (await FindOpenAsync(ProposalScopes.Get<ISession>(services), agreementId, cancellationToken) is { } open)
        {
            result.Estimate = open;
            result.AlreadyDone = true;

            return result;
        }

        var prepared = await ProposalScopes.Get<IAgreementRenewalService>(services).PrepareRenewalAsync(agreementId, cancellationToken: cancellationToken);

        if (!prepared.Succeeded || prepared.Created is not { } renewal)
        {
            foreach (var error in prepared.Errors)
            {
                result.Fail(error);
            }

            return prepared.Succeeded ? result.Fail(S["This agreement can't be renewed."]) : result;
        }

        var estimates = ProposalScopes.Get<IEstimateManager>(services);
        var settings = await _siteService.GetSettingsAsync<InvoicingSettings>();
        var today = await SiteDates.GetTodayAsync(_siteService, _clock);
        var estimate = await estimates.NewAsync(cancellationToken: cancellationToken);

        var sources = services.GetServices<IAdditionQuantitySource>();
        var quantities = new Dictionary<AgreementAddition, decimal>();

        // Counted lines show today's count. One that can't be read now is read again when the proposal is sent.
        foreach (var addition in renewal.Additions ?? [])
        {
            quantities[addition] = await AgreementAdditionCalculator.ReadQuantityAsync(renewal, addition, today, sources, cancellationToken) ?? 0m;
        }

        estimate.BillTo.Party = new PartyRef(PartyKinds.Account, renewal.AccountId);
        estimate.Reference = S["Renewal of {0}", prepared.Agreement?.Number ?? renewal.Name];
        estimate.Currency = renewal.Currency;
        estimate.PricesIncludeTax = settings.PricesIncludeTax;
        // The last day of the term is the last day to renew it, unless that is over.
        estimate.ExpiryDate = prepared.Agreement?.EndDate is { } end && end >= today ? end : null;
        estimate.Lines = [.. (renewal.Additions ?? []).Select(addition => new DocumentLine
        {
            Id = IdGenerator.GenerateId(),
            Kind = DocumentLineKind.Recurring,
            ProductId = addition.ProductId,
            Name = addition.Description,
            Quantity = quantities[addition],
            UnitPrice = addition.UnitPrice,
            // Its tax when the agreement says it; otherwise the product's, which is written on it when it is sent.
            TaxCategoryCode = addition.TaxCategoryCode,
            TaxTreatment = addition.TaxTreatment,
            TaxTreatmentReason = addition.TaxTreatmentReason,
            // The line it renews, so the agreement goes on with it: how it is counted, its days and what it cost.
            SourceType = ProposalsConstants.AgreementLineSource,
            SourceId = addition.Id,
            EstimateOptions = new EstimateLineOptions
            {
                Recurrence = new EstimateRecurrence
                {
                    Frequency = addition.Frequency switch
                    {
                        AdditionFrequency.Quarter => EstimateRecurringFrequency.Quarter,
                        AdditionFrequency.Year => EstimateRecurringFrequency.Year,
                        _ => EstimateRecurringFrequency.Month,
                    },
                    IsCounted = !string.IsNullOrEmpty(addition.QuantitySource),
                },
            },
        })];
        estimate.Put(await GetTermsAsync(services, agreementId, isMadeByPolicy, cancellationToken));

        await EstimateCalculation.ApplyAsync(ProposalScopes.Get<IDocumentCalculator>(services), services.GetServices<IEstimateLinePricer>(), estimate, settings, issueDate: null, cancellationToken);
        await estimates.CreateAsync(estimate, cancellationToken);

        result.Estimate = estimate;

        return result;
    }

    // Whoever signed the agreement signs its renewal, unless someone chooses otherwise.
    private static async Task<ProposalTerms> GetTermsAsync(IServiceProvider services, string agreementId, bool isMadeByPolicy, CancellationToken cancellationToken)
    {
        var terms = new ProposalTerms
        {
            RequiresSignature = true,
            RenewsAgreementId = agreementId,
            IsMadeByPolicy = isMadeByPolicy,
            // A renewal invoices nothing by itself.
            DeductPrepayments = false,
        };
        var signed = await ProposalScopes.Get<ISession>(services)
            .Query<Estimate, ProposalIndex>(index => index.AgreementId == agreementId, collection: InvoicingConstants.CollectionName)
            .FirstOrDefaultAsync(cancellationToken);

        if (signed?.GetProposalOffer()?.Signer is { } signer)
        {
            terms.SignerName = signer.Name;
            terms.SignerEmail = signer.Email;
            terms.SignerParty = signer.Party;
        }

        return terms;
    }
}
