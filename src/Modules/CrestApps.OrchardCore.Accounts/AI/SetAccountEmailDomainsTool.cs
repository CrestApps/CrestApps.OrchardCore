using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Accounts.Services;
using Microsoft.Extensions.AI;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;

namespace CrestApps.OrchardCore.Accounts.AI;

/// <summary>
/// Sets the e-mail domains whose people belong to an account, as the account's E-mail domains editor does
/// (<see cref="AccountEmailDomainRules"/>): the list given replaces the stored one, an e-mail address counts for its
/// domain, and saving the account refuses a public mail provider's domain and a domain another account lists. It needs
/// <c>EditContent</c> on the account, and the change is saved the way the editor's buttons save it.
/// </summary>
internal sealed class SetAccountEmailDomainsTool : AccountsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "setAccountEmailDomains";

    /// <summary>
    /// The most domains the tool takes at once.
    /// </summary>
    public const int MaxDomains = 50;

    private static readonly JsonElement _jsonSchema = Schema(
    $$"""
    {
      "type": "object",
      "properties": {
        "contentItemId": {
          "type": "string",
          "description": "The account's id, from listAccounts."
        },
        "domains": {
          "type": "array",
          "items": { "type": "string" },
          "description": "Every e-mail domain whose people belong to the account, such as contoso.com, at most {{MaxDomains}}. It replaces the stored list: include the domains that stay, and an empty list removes them all. An e-mail address counts for its domain."
        },
        "saveAsDraft": {
          "type": "boolean",
          "description": "{{SaveAsDraftDescription}}"
        }
      },
      "required": ["contentItemId", "domains"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Sets the e-mail domains whose people belong to an account (such as contoso.com), replacing the stored list, so a message or request from an address on one of them is filed under the account. A public mail provider's domain, or one another account lists, is refused.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (!Has(arguments, "domains"))
        {
            return "Nothing was changed: give the domains, as the whole list the account should have.";
        }

        var (account, error) = await LoadAccountAsync(services, ReadString(arguments, "contentItemId"), AccountsConstants.ContentParts.EmailDomains);

        if (account is null)
        {
            return error;
        }

        if (!await IsAuthorizedAsync(services, caller, CommonPermissions.EditContent, account))
        {
            return NotAllowedMessage;
        }

        var entries = ReadStringList(arguments, "domains") ?? [];
        var (domains, dropped) = AccountEmailDomainRules.Parse(entries);

        if (dropped.Count > 0)
        {
            return $"Nothing was changed: {string.Join(", ", dropped.Select(entry => $"'{entry}'"))} is not an e-mail domain. Give domains such as contoso.com.";
        }

        if (domains.Count > MaxDomains)
        {
            return $"Nothing was changed: give at most {MaxDomains} domains.";
        }

        var previous = GetPart<AccountEmailDomainsPart>(account)?.Domains ?? [];
        var (item, published, saveError) = await SaveAccountAsync(services, caller, account, ReadBool(arguments, "saveAsDraft") == true, version =>
            version.Alter<AccountEmailDomainsPart>(part => part.Domains = domains));

        if (item is null)
        {
            return saveError;
        }

        return Json(new
        {
            contentItemId = item.ContentItemId,
            account = item.DisplayText,
            domains,
            added = domains.Except(previous, StringComparer.Ordinal).ToList(),
            removed = previous.Except(domains, StringComparer.Ordinal).ToList(),
            published,
            savedAsDraft = !published,
            message = published
                ? "The account's e-mail domains were saved and the account was published."
                : "The account's e-mail domains were saved in a draft. The published account, if any, keeps its domains until the draft is published.",
        });
    }
}
