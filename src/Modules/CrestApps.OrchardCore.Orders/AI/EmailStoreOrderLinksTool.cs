using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Orders.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Orders.AI;

/// <summary>
/// "Find my order" for a shopper who may not be signed in, as that page does
/// (<see cref="GuestOrderLookupService.EmailLinksAsync"/>): emails the signed links to every order placed with an
/// address in the last year, to that address only, with the same limits as the page. The answer is the same whether or
/// not the address has orders, so it never tells who has bought here, and no link is ever returned in the chat. It asks
/// for approval, because it sends an email.
/// </summary>
internal sealed class EmailStoreOrderLinksTool : OrdersAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "emailStoreOrderLinks";

    /// <summary>
    /// The answer for any email address, whether or not it has orders.
    /// </summary>
    public const string SentMessage = "If any orders were placed with that email in the last year, an email with a link to each is on its way to it. The links are only ever sent to that email.";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "email": {
          "type": "string",
          "description": "The email the orders were placed with."
        }
      },
      "required": ["email"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "For a shopper, signed in or not: emails the links to every order placed with an email address in the last year, to that address only. Each link opens the order's page with its details, shipping and returns. The answer never says whether the address has orders.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override bool RequiresSignIn => false;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var clientAddress = services.GetService<IHttpContextAccessor>()?.HttpContext?.Connection.RemoteIpAddress?.ToString();

        if (!await services.GetRequiredService<GuestOrderLookupService>().EmailLinksAsync(ReadString(arguments, "email"), clientAddress, cancellationToken))
        {
            return "Nothing was sent: give the email address the orders were placed with.";
        }

        return SentMessage;
    }
}
