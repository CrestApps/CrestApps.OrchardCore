using System.Text.Json;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.Stripe.Api;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;
using Stripe;

namespace CrestApps.OrchardCore.Stripe.AI;

internal sealed class ListCardReadersTool : AIFunction
{
    public const string TheName = "listCardReaders";

    private static readonly Permission _sell = new("SellAtRegister");

    public override string Name => TheName;

    public override string Description => "Lists up to 100 Stripe Terminal readers and their status. Readers are paired in the till app. Never ask for a device code in chat.";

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
        if (!await authorization.AuthorizeAsync(user, _sell))
        {
            return "You cannot access card readers.";
        }

        try
        {
            var readers = await StripeTerminalReaders.ListAsync(services.GetRequiredService<StripeClient>(), cancellationToken);
            return JsonSerializer.Serialize(new { readers }, JsonSerializerOptions.Web);
        }
        catch (StripeException)
        {
            return "Stripe could not list the readers. Check the Stripe connection.";
        }
    }
}
