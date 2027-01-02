using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Payments.Models;
using CrestApps.OrchardCore.Subscriptions.Extensions;
using CrestApps.OrchardCore.Subscriptions.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Subscriptions.Services;

/// <summary>
/// The words the subscription screens show for stored values: statuses, history events, billing intervals, and
/// payment methods. The stored values are identifiers, not text a customer or an operator should have to read.
/// </summary>
public sealed class SubscriptionDisplayText
{
    private readonly IEnumerable<ICheckoutPaymentProvider> _paymentProviders;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SubscriptionDisplayText"/> class.
    /// </summary>
    /// <param name="paymentProviders">The registered payment providers, which name their own methods.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SubscriptionDisplayText(
        IEnumerable<ICheckoutPaymentProvider> paymentProviders,
        IStringLocalizer<SubscriptionDisplayText> stringLocalizer)
    {
        _paymentProviders = paymentProviders;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the label for a subscription's status, the same one its badge shows.
    /// </summary>
    /// <param name="status">The status.</param>
    public string StatusName(SubscriptionStatus status)
        => StatusName(status, S);

    /// <summary>
    /// Gets the label for a subscription's status without the payment providers, for a service one of them may depend on.
    /// </summary>
    /// <param name="status">The status.</param>
    /// <param name="S">The string localizer of this class.</param>
    internal static string StatusName(SubscriptionStatus status, IStringLocalizer S)
        => status switch
        {
            SubscriptionStatus.Active => S["Active"],
            SubscriptionStatus.Trialing => S["Trial"],
            SubscriptionStatus.PastDue => S["Past due"],
            SubscriptionStatus.Canceled => S["Canceled"],
            SubscriptionStatus.Expired => S["Expired"],
            SubscriptionStatus.Paused => S["Paused"],
            SubscriptionStatus.Incomplete => S["Incomplete"],
            _ => status.ToString(),
        };

    /// <summary>
    /// Gets the label for an entry in a subscription's history.
    /// </summary>
    /// <param name="type">The event type.</param>
    public string EventTypeName(SubscriptionEventType type)
        => type switch
        {
            SubscriptionEventType.Created => S["Started"],
            SubscriptionEventType.Renewed => S["Renewed"],
            SubscriptionEventType.PaymentFailed => S["Payment failed"],
            SubscriptionEventType.Canceled => S["Canceled"],
            SubscriptionEventType.Expired => S["Expired"],
            SubscriptionEventType.Paused => S["Billing paused"],
            SubscriptionEventType.Resumed => S["Billing resumed"],
            SubscriptionEventType.Changed => S["Changed"],
            SubscriptionEventType.Note => S["Note"],
            _ => type.ToString(),
        };

    /// <summary>
    /// Gets the label for a site provisioning job's status.
    /// </summary>
    /// <param name="status">The status.</param>
    public string ProvisioningStatusName(TenantProvisioningStatus status)
        => status switch
        {
            TenantProvisioningStatus.Pending => S["Waiting"],
            TenantProvisioningStatus.Running => S["Being created"],
            TenantProvisioningStatus.Succeeded => S["Created"],
            TenantProvisioningStatus.Failed => S["Retrying"],
            TenantProvisioningStatus.Abandoned => S["Abandoned"],
            TenantProvisioningStatus.AwaitingPayment => S["Waiting for payment"],
            _ => status.ToString(),
        };

    /// <summary>
    /// Gets the label for where a site provisioning job stands: its status, or that it waits for a person.
    /// </summary>
    /// <param name="job">The job.</param>
    public string ProvisioningStatusName(TenantProvisioningJob job)
    {
        ArgumentNullException.ThrowIfNull(job);

        return job.IsWaitingForPerson ? NeedsAttention : ProvisioningStatusName(job.Status);
    }

    /// <summary>
    /// Gets the label for a site provisioning job that waits for a person.
    /// </summary>
    public string NeedsAttention
        => S["Needs attention"];

    /// <summary>
    /// Gets how often a subscription bills, for example "every month" or "every 3 months".
    /// </summary>
    /// <param name="count">The number of <paramref name="type"/> units in one cycle.</param>
    /// <param name="type">The unit.</param>
    public string BillingInterval(int count, DurationType type)
    {
        if (count <= 1)
        {
            return type switch
            {
                DurationType.Day => S["every day"],
                DurationType.Week => S["every week"],
                DurationType.Month => S["every month"],
                DurationType.Year => S["every year"],
                _ => type.ToString(),
            };
        }

        return type switch
        {
            DurationType.Day => S["every {0} days", count],
            DurationType.Week => S["every {0} weeks", count],
            DurationType.Month => S["every {0} months", count],
            DurationType.Year => S["every {0} years", count],
            _ => $"{count} {type}",
        };
    }

    /// <summary>
    /// Gets a recurring price with how often it bills, for example "USD 20.00 every month".
    /// </summary>
    /// <param name="amount">The amount billed each cycle.</param>
    /// <param name="currency">The ISO-4217 code of the currency the amount is in.</param>
    /// <param name="count">The number of <paramref name="type"/> units in one cycle.</param>
    /// <param name="type">The unit.</param>
    public string RecurringPrice(decimal amount, string currency, int count, DurationType type)
        => S["{0} {1}", PriceFormatting.Format(amount, currency), BillingInterval(count, type)];

    /// <summary>
    /// Gets the name of a payment method, falling back to its stored key when its provider is no longer enabled.
    /// </summary>
    /// <param name="providerKey">The stored provider key.</param>
    public string PaymentMethodName(string providerKey)
        => _paymentProviders.GetPaymentMethodName(providerKey);

    /// <summary>
    /// Says why a plan can't be changed, in words for the subscriber and for staff.
    /// </summary>
    /// <param name="problem">The problem.</param>
    /// <returns>A sentence, or <see langword="null"/> when nothing is wrong.</returns>
    public string PlanChangeProblem(SubscriptionPlanChangeProblem problem)
        => problem switch
        {
            SubscriptionPlanChangeProblem.None => null,
            SubscriptionPlanChangeProblem.NotRunning => S["Only a subscription that is running and paid can be changed to another plan."],
            SubscriptionPlanChangeProblem.Ending => S["This subscription ends at the end of the paid period, so its plan can't be changed."],
            SubscriptionPlanChangeProblem.FixedTerm => S["This subscription was bought for a fixed number of payments, so its plan can't be changed."],
            SubscriptionPlanChangeProblem.SeveralItems => S["This subscription bills more than one item, so its plan can't be changed here."],
            SubscriptionPlanChangeProblem.NotSupported => S["The plan of this subscription can't be changed online, because of the way it is paid."],
            SubscriptionPlanChangeProblem.NotReady => S["What was bought with this subscription is still being made. Try again when it is ready."],
            SubscriptionPlanChangeProblem.ChangeWaiting => S["A change of plan is already waiting. Take it back first to choose another plan."],
            SubscriptionPlanChangeProblem.NotOffered => S["This plan is no longer offered. Choose another one."],
            SubscriptionPlanChangeProblem.SamePlan => S["The subscription is on this plan already."],
            SubscriptionPlanChangeProblem.QuoteOutdated => S["The amounts on the page were no longer right, so nothing was changed. Look at the plan again and confirm it."],
            SubscriptionPlanChangeProblem.PaymentRefused => S["The card was refused, so nothing was changed. Change the card and try again."],
            SubscriptionPlanChangeProblem.ProviderRefused => S["The payment provider didn't accept the change, so nothing was changed."],
            SubscriptionPlanChangeProblem.ProviderUnavailable => S["The payment provider can't be reached at the moment. Try again in a few minutes."],
            SubscriptionPlanChangeProblem.InProgress => S["The change is being made. The new plan shows here as soon as the payment provider confirms it; there is no need to ask again."],
            SubscriptionPlanChangeProblem.Busy => S["Something else is changing this subscription. Try again in a moment."],
            _ => S["The plan can't be changed at the moment."],
        };
}
