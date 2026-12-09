using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Consent.Core;
using CrestApps.OrchardCore.Consent.Unsubscribe;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Consent.AI;

/// <summary>
/// Shows the signed-in person the e-mail preferences page of their own confirmed account e-mail: every choice the page
/// offers the address (such as each mailing list it is on or may join), whether each is on, and whether all marketing
/// e-mail to the address is stopped.
/// </summary>
internal sealed class ListMyEmailPreferencesTool : MyEmailPreferencesToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "listMyEmailPreferences";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {},
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Shows the signed-in person's own e-mail preferences for their confirmed account e-mail: each newsletter or mailing list they get or may join, whether it is on or waits for their confirmation, and whether all marketing e-mail to them is stopped. It takes no address and works only for the person asking.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, string address, CancellationToken cancellationToken)
    {
        var choices = await EmailPreferences.ListAsync(services.GetServices<IEmailPreferenceSource>(), address, cancellationToken);

        return Json(new
        {
            email = address,
            choices = choices.Select(choice => new
            {
                key = EmailPreferences.Key(choice.Scope),
                title = choice.Title,
                description = choice.Description,
                isOn = choice.IsOn,
                awaitsConfirmation = choice.AwaitsConfirmation,
            }).ToArray(),
            allMarketingStopped = await MarketingStoppedAsync(services, address, cancellationToken),
            note = choices.Count == 0
                ? "There is nothing to choose for this address yet."
                : "Change a choice with updateMyEmailPreferences and its key.",
        });
    }
}
