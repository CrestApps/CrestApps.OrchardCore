using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.MailingLists.Core.AI;
using CrestApps.OrchardCore.MailingLists.Mailchimp.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.MailingLists.Mailchimp.AI;

/// <summary>
/// Adds to a list's Mailchimp audience the merge field a member profile field is sent to (such as the welcome code), as
/// the <b>Create Merge Field</b> button of the list's Mailchimp card does, through
/// <see cref="MailchimpAdminService.CreateMergeFieldAsync"/>. The list's Mailchimp card must name the merge field first.
/// The caller needs <b>Manage mailing lists</b>.
/// </summary>
internal sealed class CreateMailchimpMergeFieldTool : MailingListsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "createMailchimpMergeField";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "listId": {
          "type": "string",
          "description": "The id of a list kept in Mailchimp, from listMailingLists."
        },
        "field": {
          "type": "string",
          "description": "The member profile field whose merge field to add, as the Field of the list's MergeFields rows names it, such as WelcomeCode."
        }
      },
      "required": ["listId", "field"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Adds to a mailing list's Mailchimp audience the text merge field a member profile field (such as the welcome code) is sent to, unless the audience has it already. Name the merge field on the list's Mailchimp card with saveRecord first.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => MailingListsPermissions.ManageMailingLists;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var listId = ReadString(arguments, "listId");
        var field = ReadString(arguments, "field");

        if (listId is null || field is null)
        {
            return "Nothing was done: give the list's id and the profile field's name.";
        }

        var result = await services.GetRequiredService<MailchimpAdminService>().CreateMergeFieldAsync(listId, field, cancellationToken);

        return result.Outcome switch
        {
            MailchimpAdminOutcome.Succeeded => Json(new
            {
                listId,
                field,
                mergeField = result.MergeTag,
                created = true,
                message = $"The {result.MergeTag} merge field was added to the audience.",
            }),
            MailchimpAdminOutcome.AlreadyDone => Json(new
            {
                listId,
                field,
                mergeField = result.MergeTag,
                created = false,
                message = $"The audience already has the {result.MergeTag} merge field. Nothing changed.",
            }),
            MailchimpAdminOutcome.InvalidMergeTag => $"Nothing was done: the list's Mailchimp card names no valid merge field for '{field}'. Set it in the list's MergeFields rows with saveRecord (a tag of up to 10 capital letters, digits and underscores, such as OFFER) first.",
            MailchimpAdminOutcome.Refused => $"Nothing was done: Mailchimp refused to add the merge field ({(int)result.StatusCode} {result.Title}). {result.Detail}",
            _ => MailchimpToolMessages.ListProblem(result, listId),
        };
    }
}
