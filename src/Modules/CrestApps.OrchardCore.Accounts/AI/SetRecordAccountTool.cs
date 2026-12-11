using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Accounts.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;

namespace CrestApps.OrchardCore.Accounts.AI;

/// <summary>
/// Places a record that can belong to an account (such as a contact) in an account, moves it to another one, or takes it
/// out, as the Account picker on the record's editor does (<see cref="AccountPickerRules"/>): only a type an account can
/// hold is placed, a record kept in a list that is not an account is left to that list, and the record goes only into an
/// account the caller may see. It needs <c>EditContent</c> on the record, and the change is saved the way the editor's
/// buttons save it.
/// </summary>
internal sealed class SetRecordAccountTool : AccountsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "setRecordAccount";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "contentItemId": {
          "type": "string",
          "description": "The id of the record to place, such as a contact's content item id."
        },
        "accountId": {
          "type": "string",
          "description": "The id of the account to place the record in, from listAccounts. An empty text takes the record out of its account."
        },
        "saveAsDraft": {
          "type": "boolean",
          "description": "true to save the change in a draft of the record without publishing it. Required when the record has unpublished changes. Refused for a published record whose type keeps no drafts."
        }
      },
      "required": ["contentItemId", "accountId"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Places a record that can belong to an account, such as a contact, in an account, moves it to another account, or takes it out of its account (empty accountId), as the Account picker on the record's editor does.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (!Has(arguments, "accountId"))
        {
            return "Nothing was changed: give the accountId to place the record in, or an empty text to take it out of its account.";
        }

        var contentItemId = ReadString(arguments, "contentItemId");
        var record = contentItemId is null ? null : await services.GetRequiredService<IContentManager>().GetAsync(contentItemId, VersionOptions.Latest);

        if (record is null)
        {
            return $"Nothing was changed: no record has the id '{contentItemId}'.";
        }

        var rules = services.GetRequiredService<AccountPickerRules>();

        if (!await rules.AppliesToAsync(record.ContentType))
        {
            return $"Nothing was changed: a {record.ContentType} can't belong to an account. The account types offer only the content types listed on them.";
        }

        if (!await IsAuthorizedAsync(services, caller, CommonPermissions.EditContent, record))
        {
            return NotAllowedMessage;
        }

        var (currentId, currentType) = AccountPickerRules.GetContainer(record);

        if (await rules.IsHeldByAnotherListAsync(currentType))
        {
            return $"Nothing was changed: {record.DisplayText} is kept in a list of the type {currentType}, which is not an account, so it belongs to that list.";
        }

        var accountId = ReadString(arguments, "accountId");
        ContentItem account = null;

        if (accountId is not null)
        {
            account = await rules.FindAccountAsync(accountId, caller);

            if (account is null)
            {
                return $"Nothing was changed: no account you may see has the id '{accountId}'. Use listAccounts to find it.";
            }
        }

        if (string.Equals(currentId, account?.ContentItemId, StringComparison.Ordinal))
        {
            return Json(new
            {
                contentItemId = record.ContentItemId,
                record = record.DisplayText,
                accountId = account?.ContentItemId,
                account = account?.DisplayText,
                changed = false,
                message = account is null ? $"{record.DisplayText} already belongs to no account." : $"{record.DisplayText} already belongs to {account.DisplayText}.",
            });
        }

        var previous = currentId is null ? null : await services.GetRequiredService<IContentManager>().GetAsync(currentId, VersionOptions.Latest);
        var (item, published, saveError) = await SaveAccountAsync(services, caller, record, ReadBool(arguments, "saveAsDraft") == true, version =>
        {
            if (account is null)
            {
                AccountPickerRules.Remove(version);
            }
            else
            {
                AccountPickerRules.Place(version, account);
            }
        }, noun: "record");

        if (item is null)
        {
            return saveError;
        }

        return Json(new
        {
            contentItemId = item.ContentItemId,
            record = item.DisplayText,
            accountId = account?.ContentItemId,
            account = account?.DisplayText,
            previousAccountId = currentId,
            previousAccount = previous?.DisplayText,
            changed = true,
            published,
            savedAsDraft = !published,
            message = (account is null ? $"{item.DisplayText} was taken out of its account" : $"{item.DisplayText} was placed in {account.DisplayText}")
                + (published ? "." : " in a draft. The published record, if any, keeps its account until the draft is published."),
        });
    }
}
