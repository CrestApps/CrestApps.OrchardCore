using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;

namespace CrestApps.OrchardCore.Tests.Invoicing;

/// <summary>
/// Splits a balance into its scheduled payments on the ledger as the installment plan service does (its own tests
/// cover the service itself), and cancels them.
/// </summary>
internal sealed class FakeSchedulePlanService : IInstallmentPlanService
{
    private static readonly Dictionary<string, List<string>> _plans = [];

    private readonly ITransactionManager _transactions;

    public FakeSchedulePlanService(ITransactionManager transactions)
    {
        _transactions = transactions;
    }

    public async Task<InstallmentPlanResult> CreateScheduleAsync(CreateInstallmentScheduleRequest request, CancellationToken cancellationToken = default)
    {
        var source = await _transactions.FindByIdAsync(request.TransactionId, cancellationToken);
        var plan = new InstallmentPlan { ItemId = Guid.NewGuid().ToString("N"), ReferenceType = source.ReferenceType, ReferenceId = source.ReferenceId, Status = InstallmentPlanStatus.Active };
        var ids = new List<string>();

        for (var i = 0; i < request.Payments.Count; i++)
        {
            var payment = await _transactions.NewAsync(cancellationToken: cancellationToken);
            payment.Title = $"Payment {i + 1}";
            payment.OwnerId = source.OwnerId;
            payment.OwnerKind = source.OwnerKind;
            payment.ReferenceType = "InstallmentPlan";
            payment.ReferenceId = plan.ItemId;
            payment.ParentReferenceType = source.ReferenceType;
            payment.ParentReferenceId = source.ReferenceId;
            payment.Currency = source.Currency;
            payment.Amount = request.Payments[i].Amount;
            payment.TotalAmount = request.Payments[i].Amount;
            payment.Status = TransactionStatus.Outstanding;
            payment.DueUtc = request.Payments[i].DueUtc;
            await _transactions.CreateAsync(payment, cancellationToken: cancellationToken);

            plan.Payments.Add(new InstallmentPlanPayment { Number = i + 1, Amount = request.Payments[i].Amount, DueUtc = request.Payments[i].DueUtc, TransactionId = payment.ItemId });
            ids.Add(payment.ItemId);
        }

        source.Status = TransactionStatus.Canceled;
        source.Events.Add(new TransactionEvent { Id = Guid.NewGuid().ToString("N"), Type = TransactionEventType.Canceled, CreatedUtc = InvoicingTestHarness.Now, Reason = "Split into payments" });
        await _transactions.UpdateAsync(source, cancellationToken: cancellationToken);
        _plans[plan.ItemId] = ids;

        return InstallmentPlanResult.Success(plan);
    }

    public async Task<InstallmentPlanResult> CancelAsync(string planId, string reason, CancellationToken cancellationToken = default)
    {
        foreach (var id in _plans[planId])
        {
            var payment = await _transactions.FindByIdAsync(id, cancellationToken);
            payment.Status = TransactionStatus.Canceled;
            await _transactions.UpdateAsync(payment, cancellationToken: cancellationToken);
        }

        return InstallmentPlanResult.Success(new InstallmentPlan { ItemId = planId });
    }

    public Task<InstallmentPlanResult> CreateAsync(CreateInstallmentPlanRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<InstallmentPlanResult> CreateFromTransactionAsync(CreateInstallmentPlanFromTransactionRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<InstallmentPlanResult> ActivateAsync(string planId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<InstallmentPlanResult> ChargeAsync(string planId, int paymentNumber, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<InstallmentPlanResult> ProcessAsync(string planId, bool waitForLock = true, CancellationToken cancellationToken = default) => throw new NotSupportedException();
}
