using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Customers.Models;
using CrestApps.OrchardCore.Customers.PersonalData;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;

namespace CrestApps.OrchardCore.Subscriptions.Services;

/// <summary>
/// Exports and anonymizes the installment plans of a person, found by their account and by the email recorded on the
/// plan, and adds the checkouts and payment-provider customer of each plan to what identifies them.
/// </summary>
/// <remarks>
/// Anonymizing removes the customer's name and email, the internal note, the description of the saved card and the
/// person's emails and names from the title and history. The schedule, amounts, statuses and dates stay, and so do the
/// provider's references to the saved card, so a plan that is still open can still be collected.
/// </remarks>
public sealed class InstallmentPlanPersonalDataContributor : ICommercePersonalDataContributor
{
    internal const int PageSize = 100;
    internal const int MaxPlans = 10_000;

    private readonly IInstallmentPlanStore _planStore;
    private readonly ITransactionManager _transactionManager;
    private readonly ISavedPaymentMethodStore _savedPaymentMethodStore;
    private readonly IPartyMembershipService _membership;
    private readonly IPaymentMethodOwnerResolver _paymentMethodOwnerResolver;

    /// <summary>
    /// Initializes a new instance of the <see cref="InstallmentPlanPersonalDataContributor"/> class.
    /// </summary>
    /// <param name="planStore">The installment plan store.</param>
    /// <param name="transactionManager">The transaction manager, which tells who pays a plan.</param>
    /// <param name="savedPaymentMethodStore">The saved payment method store, or <see langword="null"/> when none is registered.</param>
    /// <param name="membership">The party membership service, or <see langword="null"/> when none is registered.</param>
    /// <param name="paymentMethodOwnerResolver">The resolver that adds the parties paying for a payer, or <see langword="null"/> when none is registered.</param>
    public InstallmentPlanPersonalDataContributor(
        IInstallmentPlanStore planStore,
        ITransactionManager transactionManager,
        ISavedPaymentMethodStore savedPaymentMethodStore = null,
        IPartyMembershipService membership = null,
        IPaymentMethodOwnerResolver paymentMethodOwnerResolver = null)
    {
        _planStore = planStore;
        _transactionManager = transactionManager;
        _savedPaymentMethodStore = savedPaymentMethodStore;
        _membership = membership;
        _paymentMethodOwnerResolver = paymentMethodOwnerResolver;
    }

    /// <inheritdoc/>
    public async Task IdentifyAsync(CommercePersonalDataSubject subject, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(subject);

        foreach (var plan in await GetPlansAsync(subject, cancellationToken))
        {
            subject.AddName(plan.CustomerName);
            subject.AddCheckoutSession(plan.DownPaymentSessionId);

            foreach (var payment in plan.Payments ?? [])
            {
                foreach (var sessionId in payment.CheckoutSessionIds ?? [])
                {
                    subject.AddCheckoutSession(sessionId);
                }
            }

            // A plan that keeps no payment method of its own shows its payer's default, which can be an account's: that
            // provider customer isn't the person's. Their own saved payment methods name theirs.
            if (plan.PaymentMethod is { } paymentMethod &&
                (!string.IsNullOrEmpty(plan.DownPaymentSessionId) || !string.IsNullOrEmpty(plan.SavedPaymentMethodId)))
            {
                subject.AddProviderCustomer(paymentMethod.ProviderKey, paymentMethod.CustomerReference);
            }
        }
    }

    /// <inheritdoc/>
    public async Task ExportAsync(CommercePersonalDataExportContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        foreach (var plan in await GetPlansAsync(context.Subject, cancellationToken))
        {
            var record = new CommerceInstallmentPlanRecord
            {
                ItemId = plan.ItemId,
                Title = plan.Title,
                OwnerId = plan.OwnerId,
                CustomerName = plan.CustomerName,
                CustomerEmail = plan.CustomerEmail,
                Status = plan.Status.ToString(),
                Currency = plan.Currency,
                TotalAmount = plan.TotalAmount,
                DownPaymentAmount = plan.DownPaymentAmount,
                AmountPaid = plan.AmountPaid,
                InstallmentCount = plan.InstallmentCount,
                Frequency = plan.Frequency.ToString(),
                CollectionMethod = plan.CollectionMethod.ToString(),
                PaymentMethod = await GetPaymentMethodAsync(plan, cancellationToken),
                Notes = plan.Notes,
                CreatedUtc = plan.CreatedUtc,
                CompletedUtc = plan.CompletedUtc,
                CanceledUtc = plan.CanceledUtc,
            };

            foreach (var payment in (plan.Payments ?? []).OrderBy(payment => payment.Number))
            {
                if (!string.IsNullOrEmpty(payment.TransactionId))
                {
                    record.TransactionIds.Add(payment.TransactionId);
                }
            }

            context.Export.InstallmentPlans.Add(record);
        }
    }

    // The payment method that pays for an account isn't the data of the buyer the plan is with.
    private async Task<string> GetPaymentMethodAsync(InstallmentPlan plan, CancellationToken cancellationToken)
    {
        if (plan.PaymentMethod is null)
        {
            return null;
        }

        Transaction transaction = null;

        foreach (var transactionId in (plan.Payments ?? []).OrderByDescending(payment => payment.Number).Select(payment => payment.TransactionId).Where(id => !string.IsNullOrEmpty(id)))
        {
            transaction = await _transactionManager.FindByIdAsync(transactionId, cancellationToken);

            if (transaction is not null)
            {
                break;
            }
        }

        if (transaction is null)
        {
            // Nothing tells who pays: a payment method the plan kept is the one it was started with.
            return plan.ChargesDefaultPaymentMethod ? null : plan.PaymentMethod.Describe();
        }

        // The payment method the plan's own checkout kept is the buyer's.
        var keptAtCheckout = string.IsNullOrEmpty(plan.SavedPaymentMethodId) && !string.IsNullOrEmpty(plan.DownPaymentSessionId);
        CustomerPaymentMethod method = null;

        if (_savedPaymentMethodStore is not null && !keptAtCheckout)
        {
            method = plan.ChargesDefaultPaymentMethod
                ? await TransactionPaymentMethodOwners.GetDefaultAsync(
                    _savedPaymentMethodStore,
                    await TransactionPaymentMethodOwners.GetAsync(transaction, _paymentMethodOwnerResolver, cancellationToken),
                    cancellationToken)
                : string.IsNullOrEmpty(plan.SavedPaymentMethodId) ? null : await _savedPaymentMethodStore.FindByIdAsync(plan.SavedPaymentMethodId, cancellationToken);
        }

        var buyer = string.IsNullOrEmpty(plan.OwnerId)
            ? null
            : plan.OwnerKind == CustomerOwnerKind.Guest ? CustomerOwner.ForGuest(plan.OwnerId) : CustomerOwner.ForUser(plan.OwnerId);

        return await TransactionPaymentMethodOwners.MayBeNamedToAsync(transaction, method, buyer, _membership, _paymentMethodOwnerResolver, keptAtCheckout, cancellationToken)
            ? plan.PaymentMethod.Describe()
            : null;
    }

    /// <inheritdoc/>
    public async Task AnonymizeAsync(CommercePersonalDataAnonymizeContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        foreach (var plan in await GetPlansAsync(context.Subject, cancellationToken))
        {
            Anonymize(plan, context);

            await _planStore.UpdateAsync(plan, cancellationToken);

            context.Result.InstallmentPlans++;
        }
    }

    /// <summary>
    /// Removes the personal data from one plan, leaving its schedule, amounts, statuses and dates as they were.
    /// </summary>
    internal static void Anonymize(InstallmentPlan plan, CommercePersonalDataAnonymizeContext context)
    {
        plan.CustomerName = context.ReplaceName(plan.CustomerName);
        plan.CustomerEmail = null;
        plan.Title = context.Scrub(plan.Title);

        // A note is free text an administrator wrote about the customer, so none of it is kept.
        plan.Notes = null;

        if (plan.PaymentMethod is { } paymentMethod)
        {
            paymentMethod.Brand = null;
            paymentMethod.Last4 = null;
            paymentMethod.ExpirationMonth = null;
            paymentMethod.ExpirationYear = null;
        }

        foreach (var payment in plan.Payments ?? [])
        {
            payment.LastFailureMessage = context.Scrub(payment.LastFailureMessage);
        }

        foreach (var item in plan.Events ?? [])
        {
            item.Message = context.Scrub(item.Message);
            item.ActorName = context.Scrub(item.ActorName);
        }
    }

    private async Task<IReadOnlyList<InstallmentPlan>> GetPlansAsync(CommercePersonalDataSubject subject, CancellationToken cancellationToken)
    {
        var plans = new Dictionary<string, InstallmentPlan>(StringComparer.Ordinal);

        foreach (var userId in subject.UserIds.ToArray())
        {
            await CollectAsync(plans, new InstallmentPlanQuery { OwnerId = userId }, _ => true, cancellationToken);
        }

        // The search also matches titles and names that merely contain the email, so only an exact match is kept.
        foreach (var email in subject.Emails.ToArray())
        {
            await CollectAsync(plans, new InstallmentPlanQuery { Search = email }, plan => subject.IsEmail(plan.CustomerEmail), cancellationToken);
        }

        return [.. plans.Values.OrderBy(plan => plan.CreatedUtc)];
    }

    private async Task CollectAsync(Dictionary<string, InstallmentPlan> plans, InstallmentPlanQuery query, Func<InstallmentPlan, bool> belongs, CancellationToken cancellationToken)
    {
        for (var page = 1; (page - 1) * PageSize < MaxPlans; page++)
        {
            var result = await _planStore.PageAsync(page, PageSize, query, cancellationToken);
            var entries = result.Entries?.ToArray() ?? [];

            foreach (var plan in entries)
            {
                if (belongs(plan))
                {
                    plans.TryAdd(plan.ItemId, plan);
                }
            }

            if (entries.Length < PageSize)
            {
                break;
            }
        }
    }
}
