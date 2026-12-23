using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Brings the billing of an agreement up to date when it changes. What it is told only says when to look: what is billed
/// comes from the agreement itself, so being told twice, late or out of order bills nothing twice. When the billing fails
/// it throws, so the agreement tells it again later.
/// </summary>
internal sealed class AgreementChangesObserver : IAgreementObserver
{
    private readonly IAgreementBillingService _billing;
    private readonly IServiceProvider _services;
    private readonly IClock _clock;

    public AgreementChangesObserver(IAgreementBillingService billing, IServiceProvider services, IClock clock)
    {
        _billing = billing;
        _services = services;
        _clock = clock;
    }

    /// <inheritdoc/>
    public Task OnExpiringAsync(Agreement agreement, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <inheritdoc/>
    public Task OnHoursUsedAsync(Agreement agreement, int percent, AgreementBalance balance, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <inheritdoc/>
    public Task OnCreatedAsync(Agreement agreement, CancellationToken cancellationToken = default)
        => agreement.Status == AgreementStatus.Active ? StartAsync(agreement, cancellationToken) : Task.CompletedTask;

    /// <inheritdoc/>
    public Task OnUpdatedAsync(Agreement agreement, CancellationToken cancellationToken = default)
        => SyncAllAsync(agreement, cancellationToken);

    /// <inheritdoc/>
    public Task OnStatusChangedAsync(Agreement agreement, AgreementStatus from, AgreementStatus to, CancellationToken cancellationToken = default)
        => to == AgreementStatus.Active && from is AgreementStatus.Draft or AgreementStatus.PendingSignature && agreement.Status == AgreementStatus.Active
            ? StartAsync(agreement, cancellationToken)
            : SyncAllAsync(agreement, cancellationToken);

    /// <inheritdoc/>
    public async Task OnRenewedAsync(Agreement agreement, Agreement renewal, CancellationToken cancellationToken = default)
    {
        // The agreement first: what it billed isn't billed again by its renewal.
        await SyncAsync(agreement, cancellationToken);

        if (renewal.Status == AgreementStatus.Active)
        {
            await StartAsync(renewal, cancellationToken);
        }
    }

    /// <inheritdoc/>
    public Task OnAmendedAsync(Agreement agreement, AgreementAmendment amendment, CancellationToken cancellationToken = default)
        => SyncAllAsync(agreement, cancellationToken);

    /// <inheritdoc/>
    public Task OnPeriodClosedAsync(Agreement agreement, AgreementClosedPeriod period, CancellationToken cancellationToken = default)
        => SyncAsync(agreement, cancellationToken);

    /// <inheritdoc/>
    public Task OnLateUsageAsync(Agreement agreement, AgreementLateAdjustment adjustment, CancellationToken cancellationToken = default)
        => SyncAsync(agreement, cancellationToken);

    /// <inheritdoc/>
    public Task OnToppedUpAsync(Agreement agreement, AgreementEntitlement entitlement, EntitlementPurchase purchase, CancellationToken cancellationToken = default)
        => SyncAsync(agreement, cancellationToken);

    /// <inheritdoc/>
    public Task OnMilestoneBillableAsync(Agreement agreement, AgreementMilestone milestone, CancellationToken cancellationToken = default)
        => SyncAsync(agreement, cancellationToken);

    /// <inheritdoc/>
    public async Task OnTopUpFailedAsync(Agreement agreement, AgreementEntitlement entitlement, EntitlementPurchase purchase, string reason, CancellationToken cancellationToken = default)
    {
        // Finance follows it with the other payments that need someone.
        if (_services.GetService<IPaymentIssueRecorder>() is { } issues)
        {
            await issues.RecordAsync(new PaymentIssue
            {
                Kind = PaymentIssueKinds.AutoChargeFailed,
                Message = $"The top-up of '{entitlement.Name}' on the agreement {AgreementInvoiceBuilder.NameOf(agreement)} wasn't added.",
                Error = reason,
                ReferenceType = AgreementsConstants.RecordKind,
                ReferenceId = agreement.ItemId,
                ProviderReference = purchase.Id,
                Amount = entitlement.TopUp?.Price,
                Currency = agreement.Currency,
                CreatedUtc = _clock.UtcNow,
            }, cancellationToken);
        }
    }

    private async Task StartAsync(Agreement agreement, CancellationToken cancellationToken)
        => Check(agreement, await _billing.StartAsync(agreement.ItemId, cancellationToken: cancellationToken));

    private async Task SyncAsync(Agreement agreement, CancellationToken cancellationToken)
        => Check(agreement, await _billing.SyncAsync(agreement.ItemId, cancellationToken));

    // What a renewal bills of a period it shares with the agreement it renews decides what is left to that one, which may be
    // done with by now.
    private async Task SyncAllAsync(Agreement agreement, CancellationToken cancellationToken)
    {
        await SyncAsync(agreement, cancellationToken);

        if (string.IsNullOrEmpty(agreement.ParentAgreementId))
        {
            return;
        }

        foreach (var id in (await _services.GetRequiredService<IAgreementVersionService>().ListIdsAsync(agreement, cancellationToken)).Where(id => id != agreement.ItemId))
        {
            if (await _billing.FindAsync(id, cancellationToken) is not null
                && await _services.GetRequiredService<IAgreementManager>().FindByIdAsync(id, cancellationToken) is { } earlier)
            {
                await SyncAsync(earlier, cancellationToken);
            }
        }
    }

    private static void Check(Agreement agreement, AgreementBillingResult result)
    {
        // An agreement without an account stays as it is however often it is told.
        if (!result.Succeeded && !string.IsNullOrEmpty(agreement.AccountId))
        {
            throw new InvalidOperationException(string.Join(" ", result.Errors));
        }
    }
}
