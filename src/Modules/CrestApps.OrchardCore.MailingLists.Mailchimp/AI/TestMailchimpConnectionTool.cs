using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.MailingLists.Core.AI;
using CrestApps.OrchardCore.MailingLists.Mailchimp.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.MailingLists.Mailchimp.AI;

/// <summary>
/// Asks Mailchimp to answer with the saved settings, as the <b>Test Connection</b> button of the Mailing Lists settings
/// does, through <see cref="MailchimpAdminService.TestConnectionAsync"/>. It never reads or returns the API key. The
/// caller needs <b>Manage the mailing lists settings</b>.
/// </summary>
internal sealed class TestMailchimpConnectionTool : MailingListsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "testMailchimpConnection";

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
    public override string Description => "Checks that the saved Mailchimp settings work: Mailchimp is called with the API key the settings' secret holds, and the answer says whether it accepted it, refused it or could not be reached. The key is never shown.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => MailingListsPermissions.ManageMailingListSettings;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var result = await services.GetRequiredService<MailchimpAdminService>().TestConnectionAsync(cancellationToken);

        return Json(new
        {
            works = result.Outcome == MailchimpAdminOutcome.Succeeded,
            host = result.Host,
            message = result.Outcome switch
            {
                MailchimpAdminOutcome.Succeeded => $"Mailchimp answered at {result.Host}: the settings work.",
                MailchimpAdminOutcome.Refused => $"Mailchimp refused the API key ({(int)result.StatusCode} {result.Title}). Check the secret named in the Mailing Lists settings and the server prefix.",
                MailchimpAdminOutcome.Unreachable => $"Mailchimp could not be reached from this server at {result.Host}.",
                _ => "Mailchimp is not set up: the Mailing Lists settings name no secret, or the secret is missing or empty. Choose the secret that holds the API key under Settings > Mailing Lists; the key is added under Secrets, never through the chat.",
            },
        });
    }
}
