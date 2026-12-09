using System.Text.Json;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.Stripe.Api;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;
using Stripe;

namespace CrestApps.OrchardCore.Stripe.AI;

internal sealed class ListCardReadersTool : AIFunction
{
    public const string TheName = "listCardReaders";

    internal static readonly Permission Manage = new("ManageRegisters");
    private static readonly Permission _sell = new("SellAtRegister");

    public override string Name => TheName;

    public override string Description => "Lists up to 100 Stripe Terminal readers and their status. To pair a reader, send the register manager to the pairing page. Never ask for a device code in chat.";

    public override JsonElement JsonSchema { get; } = JsonSerializer.Deserialize<JsonElement>("""
        {"type":"object","properties":{},"additionalProperties":false}
        """);

    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var services = arguments.Services;
        var http = services.GetService<IHttpContextAccessor>()?.HttpContext;
        var user = services.GetService<IUserAccessor>()?.User ?? http?.User;
        if (user?.Identity?.IsAuthenticated != true || arguments.Count != 0)
        {
            return "Sign in and call this tool without arguments. Never enter a pairing code in chat.";
        }

        var authorization = services.GetRequiredService<IAuthorizationService>();
        var canList = await authorization.AuthorizeAsync(user, _sell);
        var canPair = await authorization.AuthorizeAsync(user, Manage);
        if (!canList && !canPair)
        {
            return "You cannot access card readers.";
        }

        var pairingPage = canPair ? services.GetRequiredService<LinkGenerator>().GetPathByAction(
            "Pair", "CardReader", new { area = "CrestApps.OrchardCore.Stripe" }, pathBase: http?.Request.PathBase ?? default) : null;
        try
        {
            var readers = canList ? await StripeTerminalReaders.ListAsync(services.GetRequiredService<StripeClient>(), cancellationToken) : null;
            return JsonSerializer.Serialize(new { readers, pairingPage }, JsonSerializerOptions.Web);
        }
        catch (StripeException)
        {
            return "Stripe could not list the readers. Check the Stripe connection.";
        }
    }
}
