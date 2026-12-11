using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.Plaid.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Plaid.AI;

/// <summary>
/// Tests the saved Plaid settings as the Test button of Settings › Plaid does: it asks Plaid for a link token and says
/// whether Plaid answered. It needs <see cref="PlaidPermissions.ManagePlaidSettings"/>, and never returns the secret or
/// the token.
/// </summary>
internal sealed class TestPlaidConnectionTool : AIFunction
{
    public const string TheName = "testPlaidConnection";

    public const string NotAllowedMessage = "You are not allowed to use this function.";

    private static readonly JsonElement _schema = JsonSerializer.Deserialize<JsonElement>("""
        {
          "type": "object",
          "properties": {},
          "additionalProperties": false
        }
        """);

    public override string Name => TheName;

    public override string Description => "Tests the saved Plaid settings (client id, environment and the secret they name) by asking Plaid for a link token, and says whether they work, and if not, what Plaid answered. It changes nothing and never shows the secret or the token.";

    public override JsonElement JsonSchema => _schema;

    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>
    {
        ["Strict"] = false,
    };

    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;
        var caller = services.GetService<IUserAccessor>()?.User;

        if (caller?.Identity?.IsAuthenticated != true)
        {
            caller = services.GetService<IHttpContextAccessor>()?.HttpContext?.User;
        }

        if (caller?.Identity?.IsAuthenticated != true
            || services.GetService<IAuthorizationService>() is not { } authorization
            || !await authorization.AuthorizeAsync(caller, PlaidPermissions.ManagePlaidSettings))
        {
            return NotAllowedMessage;
        }

        var result = await services.GetRequiredService<PlaidConnectionTester>().TestAsync(caller.FindFirstValue(ClaimTypes.NameIdentifier), cancellationToken);

        return JsonSerializer.Serialize(new
        {
            works = result.Outcome == PlaidConnectionTestOutcome.Works,
            outcome = result.Outcome.ToString(),
            environment = result.Environment?.ToString(),
            errorType = result.ErrorType,
            errorCode = result.ErrorCode,
            message = result.Outcome switch
            {
                PlaidConnectionTestOutcome.Works => $"Plaid answered: the {result.Environment} settings work.",
                PlaidConnectionTestOutcome.Refused => $"Plaid refused the settings: {result.ErrorType} {result.ErrorCode}. Check the client id, the environment and the secret in Settings > Plaid.",
                PlaidConnectionTestOutcome.Unreachable => "Plaid could not be reached from this server.",
                _ => "Plaid is not set up: enter the client id in Settings > Plaid and choose a secret that exists and holds the Plaid secret.",
            },
        }, JsonSerializerOptions.Web);
    }
}
