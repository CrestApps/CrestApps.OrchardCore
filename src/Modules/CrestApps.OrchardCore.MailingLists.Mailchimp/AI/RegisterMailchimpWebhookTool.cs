using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.MailingLists.Core.AI;
using CrestApps.OrchardCore.MailingLists.Mailchimp.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.MailingLists.Mailchimp.AI;

/// <summary>
/// Registers a list's webhook on its Mailchimp audience, as the <b>Register Webhook</b> button of the list's Mailchimp
/// card does, through <see cref="MailchimpAdminService.RegisterWebhookAsync"/>: the webhook registered before is deleted,
/// and a new one with a new secret address brings Mailchimp's unsubscribes and bounces back. The webhook's secrets are
/// kept protected and never returned. The caller needs <b>Manage mailing lists</b>.
/// </summary>
internal sealed class RegisterMailchimpWebhookTool : MailingListsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "registerMailchimpWebhook";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "listId": {
          "type": "string",
          "description": "The id of a list kept in Mailchimp, from listMailingLists."
        }
      },
      "required": ["listId"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Registers the webhook of a mailing list kept in Mailchimp on its audience, so Mailchimp tells the site at once about unsubscribes, bounces and profile changes. The webhook registered before is deleted at Mailchimp first. Mailchimp must reach the site's base URL from the internet.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => MailingListsPermissions.ManageMailingLists;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (ReadString(arguments, "listId") is not { } listId)
        {
            return "Nothing was done: give the list's id. Use listMailingLists to find it.";
        }

        var result = await services.GetRequiredService<MailchimpAdminService>().RegisterWebhookAsync(listId, cancellationToken);

        if (result.Outcome == MailchimpAdminOutcome.Succeeded)
        {
            if (await CommitAsync(services, cancellationToken) is { } error)
            {
                return error;
            }

            return Json(new
            {
                listId,
                registered = true,
                signed = result.WebhookSigned,
                message = result.WebhookSigned
                    ? "The webhook is registered, and the site checks the signature of each of its requests."
                    : "The webhook is registered. Mailchimp returned no signing secret, so requests are checked by the secret in the webhook's address.",
            });
        }

        // The old webhook may already be gone at Mailchimp: its forgetting is kept, so nothing stale is left.
        if (await CommitAsync(services, cancellationToken) is { } failed)
        {
            return failed;
        }

        return result.Outcome switch
        {
            MailchimpAdminOutcome.NoSiteUrl => "Nothing was done: the webhook's address could not be built. Set the site's base URL under Settings > General first.",
            MailchimpAdminOutcome.Refused => $"Nothing was done: Mailchimp refused the webhook ({(int)result.StatusCode} {result.Title}). {result.Detail} Mailchimp must reach {result.Host} from the internet.",
            _ => MailchimpToolMessages.ListProblem(result, listId),
        };
    }
}
