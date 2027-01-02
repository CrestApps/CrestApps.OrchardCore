using CrestApps.OrchardCore.AI.Calls;
using CrestApps.OrchardCore.Customers.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Customers.AI;

/// <summary>
/// Says how much store credit or how many points a call gives to or takes from which customer, before a person approves it.
/// </summary>
internal sealed class StoreCreditCallDescriber : IAIToolCallDescriber
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="StoreCreditCallDescriber"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public StoreCreditCallDescriber(
        IStringLocalizer<StoreCreditCallDescriber> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async ValueTask<string> DescribeAsync(string toolName, AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var (customer, _) = await CustomersAIToolBase.FindCustomerAsync(arguments.Services, arguments, cancellationToken);

        if (customer is null)
        {
            return S["This will be refused: the customer was not found."];
        }

        if (toolName == AdjustCustomerLoyaltyPointsTool.TheName)
        {
            var points = CustomersAIToolBase.ReadInt(arguments, "points");

            return points switch
            {
                not null when CustomerBalanceRules.CheckPoints(customer, points, "-") == CustomerBalanceProblem.NoAccount
                    => S["This will be refused: {0} has no account, and only customers with an account have points.", CustomersAIToolBase.NameOf(customer)],
                > 0 and var given => S["Give {0} {1} loyalty points.", CustomersAIToolBase.NameOf(customer), given],
                < 0 and var taken => S["Take {1} loyalty points away from {0}, but never more than they have.", CustomersAIToolBase.NameOf(customer), -taken],
                _ => null,
            };
        }

        if (CustomersAIToolBase.ReadDecimal(arguments, "amount") is not { } amount || amount == 0m ||
            CustomersAIToolBase.ReadString(arguments, "currency")?.ToUpperInvariant() is not { Length: 3 } currency)
        {
            return null;
        }

        var name = CustomersAIToolBase.NameOf(customer);

        return amount > 0m
            ? S["Give {0} {1} of store credit, which they can pay with.", name, AIToolCallText.Money(amount, currency)]
            : S["Take {1} of store credit away from {0}, but never more than they have.", name, AIToolCallText.Money(-amount, currency)];
    }
}
