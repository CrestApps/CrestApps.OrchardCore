using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.MailingLists.Core.AI;
using CrestApps.OrchardCore.MailingLists.Mailchimp.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.MailingLists.Mailchimp.AI;

/// <summary>
/// Lists the audiences of the Mailchimp account, as the audience picker of a list's Mailchimp card does, through
/// <see cref="MailchimpAdminService.GetAudiencesAsync"/>, so a list can be kept in one of them. The caller needs
/// <b>Manage mailing lists</b>, the permission of the list editor.
/// </summary>
internal sealed class ListMailchimpAudiencesTool : MailingListsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "listMailchimpAudiences";

    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(15);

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
    public override string Description => "Lists the audiences (lists) of the Mailchimp account with their ids, to choose the audience a mailing list is kept in (the AudienceId of the list's Mailchimp card in saveRecord).";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => MailingListsPermissions.ManageMailingLists;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var result = await services.GetRequiredService<MailchimpAdminService>().GetAudiencesAsync(_timeout, cancellationToken);

        return result.Outcome switch
        {
            MailchimpAdminOutcome.Succeeded => Json(new
            {
                audiences = result.Audiences.Select(audience => new { id = audience.Id, name = audience.Name }).ToArray(),
                message = result.Audiences.Count == 0 ? "The Mailchimp account has no audience yet. Create one in Mailchimp first." : null,
            }),
            MailchimpAdminOutcome.Refused => $"Nothing was listed: Mailchimp refused to list the audiences ({(int)result.StatusCode} {result.Title}). Check the Mailchimp settings with testMailchimpConnection.",
            MailchimpAdminOutcome.Unreachable => "Nothing was listed: Mailchimp could not be reached from this server.",
            _ => "Nothing was listed: Mailchimp is not set up. Choose the secret that holds the API key in the Mailing Lists settings (getSiteSettings with the group mailing-lists).",
        };
    }
}
