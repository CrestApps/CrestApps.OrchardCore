using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.AI.Agent.Users;

/// <summary>
/// Shows the signed-in user how they can sign in: whether they have a password, whether two-factor authentication is
/// on and with which methods, whether an authenticator app is set up, how many recovery codes are left, their passkeys
/// (names and dates) and their external logins. Only ever the caller's own account; it returns no key, code or secret.
/// </summary>
public sealed class GetMySignInMethodsTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "getMySignInMethods";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {},
      "required": [],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Shows how the signed-in user can sign in: password, two-factor authentication and its methods, authenticator app, recovery codes left, passkeys and external logins. Only your own account; no key or code is returned.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>()
    {
        ["Strict"] = false,
    };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;
        var caller = AgentToolAuthorization.GetCaller(services);
        var userId = caller?.FindFirstValue(ClaimTypes.NameIdentifier);

        if (string.IsNullOrEmpty(userId))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        var userManager = services.GetRequiredService<UserManager<IUser>>();

        if (await userManager.FindByIdAsync(userId) is not User user)
        {
            return "Nothing was read: your account was not found.";
        }

        var localClock = services.GetRequiredService<ILocalClock>();
        var twoFactorEnabled = userManager.SupportsUserTwoFactor && await userManager.GetTwoFactorEnabledAsync(user);
        var hasAuthenticatorApp = userManager.SupportsUserAuthenticatorKey && !string.IsNullOrEmpty(await userManager.GetAuthenticatorKeyAsync(user));
        int? recoveryCodesLeft = userManager.SupportsUserTwoFactorRecoveryCodes && twoFactorEnabled
            ? await userManager.CountRecoveryCodesAsync(user)
            : null;

        var passkeys = new List<object>();

        foreach (var passkey in user.Passkeys ?? [])
        {
            passkeys.Add(new
            {
                name = passkey.Name,
                added = await AgentToolResults.ToLocalAsync(localClock, passkey.CreatedUtc),
                lastUsed = await AgentToolResults.ToLocalAsync(localClock, passkey.LastUsedUtc),
            });
        }

        return AgentToolResults.Json(new
        {
            userName = user.UserName,
            hasPassword = await userManager.HasPasswordAsync(user),
            twoFactorEnabled,
            twoFactorMethods = twoFactorEnabled ? await userManager.GetValidTwoFactorProvidersAsync(user) : [],
            hasAuthenticatorApp,
            recoveryCodesLeft,
            passkeys,
            externalLogins = userManager.SupportsUserLogin
                ? (await userManager.GetLoginsAsync(user))
                    .Select(login => string.IsNullOrEmpty(login.ProviderDisplayName) ? login.LoginProvider : login.ProviderDisplayName)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray()
                : [],
            timeZone = await AgentToolResults.GetTimeZoneIdAsync(localClock),
            note = "Change these from your own account's security pages; a chat never adds or removes your own sign-in methods.",
        });
    }
}
