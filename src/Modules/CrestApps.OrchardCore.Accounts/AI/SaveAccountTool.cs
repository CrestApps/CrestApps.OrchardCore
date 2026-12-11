using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Accounts.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.Title.Models;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Accounts.AI;

/// <summary>
/// Creates an account (a business or a household) of an account type, or renames one, as the account's editor does: the
/// name is the account's title, a new account is published unless a draft is asked for, and a change to an existing
/// account is saved the way the editor's buttons save it (<see cref="AccountsAIToolBase"/>). Creating needs
/// <c>EditContent</c> and, to publish, <c>PublishContent</c> on an account of the type; renaming needs them on the account.
/// What else an account holds (members, locations, team, e-mail domains, business buying) is changed by the tools of
/// those parts.
/// </summary>
internal sealed class SaveAccountTool : AccountsAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "saveAccount";

    /// <summary>
    /// The longest name an account takes, as the content index keeps it.
    /// </summary>
    public const int MaxNameLength = 255;

    private static readonly JsonElement _jsonSchema = Schema(
    $$"""
    {
      "type": "object",
      "properties": {
        "contentItemId": {
          "type": "string",
          "description": "The id of the account to rename, from listAccounts. Leave it out to create an account."
        },
        "accountType": {
          "type": "string",
          "description": "The technical name of the account content type of a new account, such as Account. Needed only when the site has more than one account type."
        },
        "name": {
          "type": "string",
          "description": "The account's name, such as Contoso Ltd or The Garcia household. At most {{MaxNameLength}} characters."
        },
        "saveAsDraft": {
          "type": "boolean",
          "description": "{{SaveAsDraftDescription}} A new account is published unless this is true."
        }
      },
      "required": ["name"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Creates an account (a business or household) of an account type, or renames one, and publishes it unless a draft is asked for. Members, locations, team and e-mail domains are set with their own tools afterwards.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var name = ReadString(arguments, "name");

        if (name is null)
        {
            return "Nothing was saved: give the account's name.";
        }

        if (name.Length > MaxNameLength)
        {
            return $"Nothing was saved: an account's name is at most {MaxNameLength} characters.";
        }

        var saveAsDraft = ReadBool(arguments, "saveAsDraft") == true;

        if (ReadString(arguments, "contentItemId") is { } contentItemId)
        {
            if (Has(arguments, "accountType"))
            {
                return "Nothing was changed: an account keeps its type. Leave accountType out to rename the account.";
            }

            return await RenameAsync(services, caller, contentItemId, name, saveAsDraft);
        }

        return await CreateAsync(arguments, services, caller, name, saveAsDraft, cancellationToken);
    }

    private static async Task<object> RenameAsync(IServiceProvider services, ClaimsPrincipal caller, string contentItemId, string name, bool saveAsDraft)
    {
        var (account, error) = await LoadAccountAsync(services, contentItemId, partName: null);

        if (account is null)
        {
            return error;
        }

        if (!await IsAuthorizedAsync(services, caller, CommonPermissions.EditContent, account))
        {
            return NotAllowedMessage;
        }

        var previous = account.DisplayText;
        var (item, published, saveError) = await SaveAccountAsync(services, caller, account, saveAsDraft, version => SetName(version, name));

        if (item is null)
        {
            return saveError;
        }

        return Json(new
        {
            contentItemId = item.ContentItemId,
            name = item.DisplayText,
            previousName = previous,
            accountType = item.ContentType,
            created = false,
            published,
            savedAsDraft = !published,
            message = published
                ? $"The account was renamed {item.DisplayText} and published."
                : $"The account was renamed {item.DisplayText} in a draft. The published account, if any, keeps its name until the draft is published.",
        });
    }

    private static async Task<object> CreateAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, string name, bool saveAsDraft, CancellationToken cancellationToken)
    {
        var types = await services.GetRequiredService<IAccountContentTypeProvider>().GetAccountTypesAsync();
        var typeName = ReadString(arguments, "accountType");

        if (typeName is null && types.Count != 1)
        {
            return types.Count == 0
                ? "Nothing was created: the site has no account type. Enable the Accounts feature's Account type, or add the Account part to a content type."
                : $"Nothing was created: give the accountType of the new account, one of {string.Join(", ", types.Select(type => type.Name))}.";
        }

        var definition = typeName is null
            ? types[0]
            : types.FirstOrDefault(type => string.Equals(type.Name, typeName, StringComparison.OrdinalIgnoreCase));

        if (definition is null)
        {
            return $"Nothing was created: '{typeName}' is not an account type. Use one of {string.Join(", ", types.Select(type => type.Name))}.";
        }

        var contentManager = services.GetRequiredService<IContentManager>();
        var item = await contentManager.NewAsync(definition.Name);

        item.Owner = caller.FindFirstValue(ClaimTypes.NameIdentifier);
        item.Author = caller.Identity?.Name;

        // As the content editor: a new item of the type is the resource of the permission.
        if (!await IsAuthorizedAsync(services, caller, CommonPermissions.EditContent, item))
        {
            return NotAllowedMessage;
        }

        if (!saveAsDraft && !await IsAuthorizedAsync(services, caller, CommonPermissions.PublishContent, item))
        {
            return "Nothing was created: publishing the account needs the permission to publish it. Pass saveAsDraft: true to save it in a draft that a publisher can publish.";
        }

        SetName(item, name);

        // The tool calls of one chat message share this session. Write what earlier calls saved first, so a refused
        // account leaves them alone.
        var session = services.GetService<ISession>();

        if (session is not null)
        {
            await session.SaveChangesAsync(cancellationToken);
        }

        var validation = await contentManager.ValidateAsync(item);

        if (!validation.Succeeded)
        {
            return $"Nothing was created: the account is not valid. {string.Join(" ", validation.Errors.Select(error => error.ErrorMessage))}";
        }

        if (!await contentManager.CreateAsync(item, VersionOptions.Draft))
        {
            return "Nothing was created: a rule of the site stopped the account from being created. Create it on the Accounts page.";
        }

        var published = !saveAsDraft && await contentManager.PublishAsync(item);

        return Json(new
        {
            contentItemId = item.ContentItemId,
            name = item.DisplayText,
            accountType = item.ContentType,
            created = true,
            published,
            savedAsDraft = !published,
            message = published
                ? $"The account {item.DisplayText} was created and published. Add its members, locations and team with their tools."
                : saveAsDraft
                    ? $"The account {item.DisplayText} was created as a draft."
                    : $"The account {item.DisplayText} was created as a draft but not published: a publishing rule of the site stopped it. Publish it from its editor.",
        });
    }

    // The name is the account's title, which the title part also writes to the display text; a type without a title
    // part keeps its name in the display text alone.
    private static void SetName(ContentItem item, string name)
    {
        if (item.Has<TitlePart>())
        {
            item.Alter<TitlePart>(part => part.Title = name);
        }

        item.DisplayText = name;
    }
}
