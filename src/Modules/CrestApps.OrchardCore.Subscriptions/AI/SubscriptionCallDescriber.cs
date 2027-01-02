using CrestApps.OrchardCore.AI.Calls;
using CrestApps.OrchardCore.Subscriptions.Models;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Subscriptions.AI;

/// <summary>
/// Says what ending or pausing a subscription, or charging or canceling an installment plan, would do: the agreement or
/// the plan, the customer and the amount, read from the record.
/// </summary>
internal sealed class SubscriptionCallDescriber : IAIToolCallDescriber
{
    private readonly ILocalClock _localClock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SubscriptionCallDescriber"/> class.
    /// </summary>
    /// <param name="localClock">The clock of the user or the site.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SubscriptionCallDescriber(
        ILocalClock localClock,
        IStringLocalizer<SubscriptionCallDescriber> stringLocalizer)
    {
        _localClock = localClock;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async ValueTask<string> DescribeAsync(string toolName, AIFunctionArguments arguments, CancellationToken cancellationToken)
        => toolName is ChargeInstallmentPaymentTool.TheName or CancelInstallmentPlanTool.TheName
            ? await DescribePlanAsync(toolName, arguments, cancellationToken)
            : await DescribeSubscriptionAsync(toolName, arguments, cancellationToken);

    private async Task<string> DescribeSubscriptionAsync(string toolName, AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var id = SubscriptionsAIToolBase.ReadString(arguments, "subscriptionId");
        var (subscription, _) = await SubscriptionAgreementToolBase.FindAsync(arguments.Services, id, cancellationToken);

        if (subscription is null)
        {
            return S["This will be refused: no subscription has the id '{0}'.", id];
        }

        var price = AIToolCallText.Money(subscription.Amount, subscription.Currency);

        if (toolName == CancelSubscriptionTool.TheName)
        {
            var atPeriodEnd = SubscriptionsAIToolBase.ReadBool(arguments, "atPeriodEnd");

            return atPeriodEnd switch
            {
                not null when subscription.Status == SubscriptionStatus.Expired || (subscription.Status == SubscriptionStatus.Canceled && subscription.CancelAtPeriodEnd == atPeriodEnd)
                    => S["This will be refused: '{0}' has ended or is canceled already.", subscription.Title],
                true => S["Cancel '{0}' of {1} at the end of the period paid for, {2}. Nothing more is billed, and nothing is refunded.", subscription.Title, price, await AIToolCallText.LocalTimeAsync(_localClock, subscription.CurrentPeriodEndUtc)],
                false => S["Cancel '{0}' of {1} and end its access now. Nothing more is billed, and nothing is refunded.", subscription.Title, price],
                _ => null,
            };
        }

        return SubscriptionsAIToolBase.ReadBool(arguments, "paused") switch
        {
            true when subscription.Status is SubscriptionStatus.Canceled or SubscriptionStatus.Expired or SubscriptionStatus.Paused
                => S["This will be refused: '{0}' is paused already or has ended.", subscription.Title],
            false when subscription.Status is not (SubscriptionStatus.Paused or SubscriptionStatus.PastDue)
                => S["This will be refused: '{0}' is not paused.", subscription.Title],
            true => S["Pause '{0}': the customer is not billed {1} until it is resumed.", subscription.Title, price],
            false => S["Resume '{0}': the customer is billed {1} again from its next billing date.", subscription.Title, price],
            _ => null,
        };
    }

    private async Task<string> DescribePlanAsync(string toolName, AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var id = SubscriptionsAIToolBase.ReadString(arguments, "planId");
        var (plan, _) = await InstallmentPlanToolBase.FindPlanAsync(arguments.Services, id, cancellationToken);

        if (plan is null)
        {
            return S["This will be refused: no installment plan has the id '{0}'.", id];
        }

        if (toolName == CancelInstallmentPlanTool.TheName)
        {
            return plan.Status is InstallmentPlanStatus.Completed or InstallmentPlanStatus.Canceled
                ? S["This will be refused: the plan '{0}' has ended already.", plan.Title]
                : S["Cancel the plan '{0}' of {1}. Payments not yet received are not collected, and the {2} already received is not refunded.", plan.Title, CustomerOf(plan), AIToolCallText.Money(plan.AmountPaid, plan.Currency)];
        }

        var payment = SubscriptionsAIToolBase.TryReadInt(arguments, "paymentNumber", out var number)
            ? plan.Payments.FirstOrDefault(item => item.Number == number)
            : null;

        if (payment is null || payment.Status is InstallmentPaymentStatus.Paid or InstallmentPaymentStatus.Canceled)
        {
            return S["This will be refused: the plan '{0}' has no such payment to collect.", plan.Title];
        }

        if (!SubscriptionsAIToolBase.TryReadDecimal(arguments, "amount", out var amount) || amount != payment.Amount ||
            !string.Equals(SubscriptionsAIToolBase.ReadString(arguments, "currency"), plan.Currency, StringComparison.OrdinalIgnoreCase))
        {
            return S["This will be refused: payment {0} of the plan '{1}' is {2}, and the amount given is not.", payment.Number, plan.Title, AIToolCallText.Money(payment.Amount, plan.Currency)];
        }

        return S["Charge {0} {1} now with their saved payment method: payment {2} of the plan '{3}'.", CustomerOf(plan), AIToolCallText.Money(payment.Amount, plan.Currency), payment.Number, plan.Title];
    }

    private string CustomerOf(InstallmentPlan plan)
        => new[] { plan.CustomerName, plan.CustomerEmail }.FirstOrDefault(name => !string.IsNullOrWhiteSpace(name)) ?? S["the customer"];
}
