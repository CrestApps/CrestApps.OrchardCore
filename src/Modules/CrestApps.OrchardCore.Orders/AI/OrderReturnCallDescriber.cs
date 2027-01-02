using CrestApps.OrchardCore.AI.Calls;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Orders.AI;

/// <summary>
/// Says which return a call approves, declines or closes as exchanged, before a person approves it.
/// </summary>
internal sealed class OrderReturnCallDescriber : IAIToolCallDescriber
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="OrderReturnCallDescriber"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public OrderReturnCallDescriber(
        IStringLocalizer<OrderReturnCallDescriber> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async ValueTask<string> DescribeAsync(string toolName, AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var (orderReturn, _) = await ReturnToolSupport.FindAsync(arguments.Services, AIModuleTools.ReadString(arguments, "returnId"), AIModuleTools.ReadString(arguments, "returnNumber"), cancellationToken);

        if (orderReturn is null)
        {
            return S["This will be refused: the return was not found."];
        }

        var what = S["return {0} of {1} on order {2}", orderReturn.Number, orderReturn.CustomerName ?? orderReturn.CustomerEmail, orderReturn.OrderNumber];

        return AIModuleTools.ReadString(arguments, "action")?.ToLowerInvariant() switch
        {
            "approve" => S["Approve {0} and e-mail the buyer how to send the items back. No money is given back yet.", what],
            "decline" => S["Decline {0} and e-mail the buyer why.", what],
            "exchanged" => S["Close {0} as exchanged and e-mail the buyer.", what],
            _ => null,
        };
    }
}
