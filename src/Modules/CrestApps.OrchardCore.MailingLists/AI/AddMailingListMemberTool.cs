using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.MailingLists.Core.AI;
using CrestApps.OrchardCore.MailingLists.Core.Services;
using CrestApps.OrchardCore.MailingLists.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.MailingLists.AI;

/// <summary>
/// Adds a person to a mailing list by hand, as the member page's <b>Add Member</b> form does
/// (<see cref="MailingListAdminAdditions"/>): the caller states that they hold the person's consent and says where the
/// person gave it, both kept as the evidence of consent with the caller as the one who added them. The person is subscribed
/// at once, without any e-mail or welcome offer. An address that left the list is refused: only the person's own new
/// sign-up brings it back. The caller needs <b>Manage the members of mailing lists</b>.
/// </summary>
internal sealed class AddMailingListMemberTool : MailingListsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "addMailingListMember";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "listId": {
          "type": "string",
          "description": "The list's id, from listMailingLists."
        },
        "email": {
          "type": "string",
          "description": "The person's e-mail address, exactly as the user gave it."
        },
        "name": {
          "type": "string",
          "description": "The person's name, when the user gave it."
        },
        "whereAgreed": {
          "type": "string",
          "description": "Where and how the person gave their consent to receive the list, in the user's words, such as 'signed up on paper at the trade fair on 3 May'. Kept as the evidence of consent; at most 500 characters."
        },
        "holdsConsent": {
          "type": "boolean",
          "description": "True only when the user said in this conversation that they hold the person's consent to receive this list. Kept with the evidence, with the user as the one who added the person."
        }
      },
      "required": ["listId", "email", "whereAgreed", "holdsConsent"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Adds one person to a mailing list on the user's word that they hold the person's consent, as the list's Add Member form does: subscribed at once, without any e-mail, with where the person agreed and the user kept as the evidence of consent. An address that left the list is refused; only the person's own new sign-up brings it back.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override Permission Permission => MailingListsPermissions.ManageMailingListMembers;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (ReadString(arguments, "listId") is not { } listId)
        {
            return "Nothing was added: give the list's id. Use listMailingLists to find it.";
        }

        if (await services.GetRequiredService<IMailingListManager>().FindByIdAsync(listId, cancellationToken) is not { } list)
        {
            return $"Nothing was added: no mailing list has the id '{listId}'. Use listMailingLists to find it.";
        }

        var email = ReadString(arguments, "email");
        var whereAgreed = ReadString(arguments, "whereAgreed");

        switch (MailingListAdminAdditions.Check(email, ReadBool(arguments, "holdsConsent") == true, whereAgreed))
        {
            case MailingListAdminAdditionProblem.InvalidEmail:
                return "Nothing was added: give one valid e-mail address.";

            case MailingListAdminAdditionProblem.ConsentNotConfirmed:
                return "Nothing was added: a person is added by hand only when the user says they hold the person's consent to receive this list. Ask the user; set holdsConsent to true only when they confirm it.";

            case MailingListAdminAdditionProblem.MissingConsentNote:
                return "Nothing was added: say where and how the person gave their consent in whereAgreed, such as 'signed up on paper at the trade fair'. Ask the user if they did not say.";

            case MailingListAdminAdditionProblem.ConsentNoteTooLong:
                return $"Nothing was added: keep whereAgreed to {MailingListAdminAdditions.MaxConsentNoteLength} characters or fewer.";
        }

        var result = await services.GetRequiredService<IMailingListMemberService>().SubscribeAsync(
            MailingListAdminAdditions.CreateRequest(list.ItemId, email, ReadString(arguments, "name"), whereAgreed, GetUserId(caller)),
            cancellationToken);

        return result.Outcome switch
        {
            MailingListSubscribeOutcome.Refused => $"Nothing was added: {result.Error}",
            MailingListSubscribeOutcome.AlreadySubscribed => Json(new
            {
                memberId = result.Member?.ItemId,
                listId = list.ItemId,
                status = "subscribed",
                added = false,
                message = $"The address is already subscribed to '{list.DisplayText ?? list.Name}'. Nothing changed.",
            }),
            _ => Json(new
            {
                memberId = result.Member?.ItemId,
                listId = list.ItemId,
                status = ToCamel(result.Member?.Status.ToString()),
                added = true,
                message = $"The person was added to '{list.DisplayText ?? list.Name}' and is subscribed. No e-mail was sent. Where they agreed and that you hold their consent are kept as the evidence of consent.",
            }),
        };
    }
}
