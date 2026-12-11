using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.PointOfSale.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.PointOfSale.AI;

/// <summary>
/// Emails a register sale's receipt to an address, as the till app's API does (<see cref="PosReceiptService"/>): the
/// store's branded receipt from the Receipts settings, as the register receipt email. Only a sale of a register the caller
/// may sell at is found. It sends an email to someone, so it asks for approval.
/// </summary>
internal sealed class EmailPosReceiptTool : RegisterShiftToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "emailPosReceipt";

    private const string Refused = "Nothing was sent";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "orderId": {
          "type": "string",
          "description": "The register sale's order id."
        },
        "email": {
          "type": "string",
          "description": "The email address the buyer gave for the receipt."
        }
      },
      "required": ["orderId", "email"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Emails a register sale's receipt (the store's branded receipt) to the address the buyer gave. Needs the Receipts and Email features.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var email = ReadString(arguments, "email");

        if (email is null || !email.Contains('@', StringComparison.Ordinal))
        {
            return $"{Refused}: give the email address to send the receipt to.";
        }

        var receipts = services.GetRequiredService<PosReceiptService>();
        var orderId = ReadString(arguments, "orderId");

        if (await receipts.FindSaleAsync(orderId, caller, cancellationToken) is not { } order)
        {
            return $"{Refused}: there's no register sale with the id '{orderId}' at a register you may sell at.";
        }

        return await receipts.EmailAsync(order, email, cancellationToken) switch
        {
            PosReceiptEmailResult.Sent => Json(new
            {
                orderId = order.ItemId,
                orderNumber = order.OrderNumber,
                sent = true,
                message = $"The receipt for order {order.OrderNumber} was emailed to {email}.",
            }),
            PosReceiptEmailResult.InvalidAddress => $"{Refused}: give the email address to send the receipt to.",
            PosReceiptEmailResult.NotAvailable => $"{Refused}: turn on Receipts and Email to email receipts.",
            _ => $"{Refused}: the receipt couldn't be sent. Try again later.",
        };
    }
}
