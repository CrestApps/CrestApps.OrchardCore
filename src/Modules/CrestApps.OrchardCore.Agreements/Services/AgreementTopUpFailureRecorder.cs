using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Agreements.Services;

/// <summary>
/// Records a top-up that couldn't be charged as a payment issue for finance to follow up, when a payment issue recorder
/// is on (Checkout); otherwise the account manager is told by <see cref="AgreementAccountManagerNotifier"/> (plan M09 G).
/// </summary>
internal sealed class AgreementTopUpFailureRecorder : IAgreementObserver
{
    private readonly IServiceProvider _services;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    public AgreementTopUpFailureRecorder(IServiceProvider services, IClock clock, ILogger<AgreementTopUpFailureRecorder> logger)
    {
        _services = services;
        _clock = clock;
        _logger = logger;
    }

    public Task OnExpiringAsync(Agreement agreement, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task OnHoursUsedAsync(Agreement agreement, int percent, AgreementBalance balance, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public async Task OnTopUpFailedAsync(Agreement agreement, AgreementEntitlement entitlement, EntitlementPurchase purchase, string reason, CancellationToken cancellationToken = default)
    {
        if (_services.GetService<IPaymentIssueRecorder>() is not { } recorder)
        {
            return;
        }

        var recorded = await recorder.RecordAsync(new PaymentIssue
        {
            Kind = PaymentIssueKinds.AutoChargeFailed,
            Message = $"The top-up of agreement {agreement.Number} couldn't be charged.",
            Error = reason,
            ReferenceType = AgreementsConstants.RecordKind,
            ReferenceId = agreement.ItemId,
            ProviderReference = purchase.Id,
            Amount = entitlement.TopUp?.Price,
            Currency = agreement.Currency,
            Status = default,
            CreatedUtc = _clock.UtcNow,
        }, cancellationToken);

        if (!recorded)
        {
            _logger.LogWarning("The failed top-up of the agreement {AgreementId} couldn't be recorded as a payment issue.", agreement.ItemId);
        }
    }
}
