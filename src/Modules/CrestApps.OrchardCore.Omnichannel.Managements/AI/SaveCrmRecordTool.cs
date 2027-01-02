using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.YesSql.Core.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentFields.Fields;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Lists.Models;
using OrchardCore.Title.Models;
using YesSql;
using CoreRecordKinds = CrestApps.OrchardCore.Omnichannel.Core.Services.OmnichannelRecordKinds;

namespace CrestApps.OrchardCore.Omnichannel.Managements.AI;

/// <summary>
/// Creates or changes a lead, opportunity or contact with the rules of its editor, which the general content tool doesn't
/// know: the statuses a lead can be given, the stages of an opportunity's type and the probability each one brings, and
/// phone numbers and email addresses that are records of their own. A record that is live stays live, and a draft stays one.
/// </summary>
internal sealed class SaveCrmRecordTool : SignedInAITool
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "saveCrmRecord";

    private static readonly JsonElement _schema = Schema(
        """
        {
          "type": "object",
          "properties": {
            "id": { "type": "string", "description": "The record to change, from listCrmRecords. Leave it out to create one." },
            "kind": { "type": "string", "enum": ["lead", "opportunity", "contact"], "description": "To create a record: what it is." },
            "contentType": { "type": "string", "description": "To create a record: its content type, only when the site has more than one of the kind." },
            "accountId": { "type": "string", "description": "To create an opportunity or contact: the account it belongs to, from listCrmRecords." },
            "name": { "type": "string", "description": "The title, such as an opportunity's. The name of a person is made from fields." },
            "fields": {
              "type": "object",
              "additionalProperties": { "type": "string" },
              "description": "Text fields of the record's type by name, such as FirstName, LastName and JobTitle of a person."
            },
            "owner": { "type": "string", "description": "For leads and opportunities: who owns it, by name, user name or email address; 'me' for the signed-in user." },
            "source": { "type": "string", "description": "For leads and opportunities: where it came from, by name or ID." },
            "status": { "type": "string", "description": "For leads: the status, by name or ID. A lead is converted with convertLead, never by its status." },
            "company": { "type": "string", "description": "For leads: the company." },
            "listName": { "type": "string", "description": "For leads: the list it belongs to." },
            "rating": { "type": "string", "description": "For leads: the rating, such as Hot." },
            "stage": { "type": "string", "description": "For opportunities: the stage, by name or ID. It brings its own probability." },
            "probability": { "type": "integer", "description": "For opportunities: the chance to win it, from 1 to 100, when it isn't the stage's own." },
            "amount": { "type": "number", "description": "For opportunities: what it is worth." },
            "closeDate": { "type": "string", "description": "For opportunities: the day it is expected to close, as yyyy-MM-dd." },
            "primaryContactId": { "type": "string", "description": "For opportunities: the main contact, from listCrmRecords." },
            "addPhoneNumber": { "type": "string", "description": "For leads and contacts: a phone number to add, with its country code, such as +17025550104." },
            "phoneType": { "type": "string", "enum": ["Cell", "Home", "Office", "Work", "Other"], "description": "The type of the phone number that is added. Cell when left out." },
            "addEmailAddress": { "type": "string", "description": "For leads and contacts: an email address to add." },
            "timeZoneId": { "type": "string", "description": "For leads and contacts: the person's time zone, such as America/Los_Angeles." }
          },
          "additionalProperties": false
        }
        """);

    /// <summary>
    /// Gets the kinds of record the tool saves.
    /// </summary>
    public static IReadOnlyList<string> Kinds { get; } = [CrmRecordTypes.Lead, CrmRecordTypes.Opportunity, CrmRecordTypes.Contact];

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Creates or changes a lead, opportunity or contact of the CRM: its name and text fields, owner and source, a lead's status, company and rating, an opportunity's stage, amount, close date and main contact, and a person's phone numbers, email addresses and time zone. Give only what changes. Look with listCrmRecords first, so nobody is entered twice. Record that somebody doesn't want to be contacted with recordContactOptOut.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc/>
    protected override string Refused => "Nothing was saved";

    /// <summary>
    /// Finds the content type of a record that is created.
    /// </summary>
    /// <param name="types">The CRM's content types.</param>
    /// <param name="arguments">The arguments of the call.</param>
    /// <returns>The type, or why there is none.</returns>
    public static async Task<(string ContentType, string Problem)> FindTypeAsync(CrmRecordTypes types, IReadOnlyDictionary<string, object> arguments)
    {
        var read = new AIFunctionArguments(arguments.ToDictionary(entry => entry.Key, entry => entry.Value));
        var kind = AIModuleTools.ReadString(read, "kind")?.ToLowerInvariant();

        if (!Kinds.Contains(kind))
        {
            return (null, $"Give the id of the record to change, or the kind of the record to create: {string.Join(", ", Kinds)}.");
        }

        var all = await types.GetAsync(kind);

        if (AIModuleTools.ReadString(read, "contentType") is { } contentType)
        {
            return all.FirstOrDefault(type => string.Equals(type, contentType, StringComparison.OrdinalIgnoreCase)) is { } found
                ? (found, null)
                : (null, $"'{contentType}' is not a content type of the kind {kind}. There are: {string.Join(", ", all)}.");
        }

        return all.Count == 1
            ? (all.First(), null)
            : (null, all.Count == 0
                ? $"The site has no content type of the kind {kind}."
                : $"Say which type of {kind} it is in contentType: {string.Join(", ", all)}.");
    }

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (AIModuleTools.FindUnknownArgument(arguments, JsonSchema) is { } unknown)
        {
            return $"Nothing was saved: '{unknown}' is not an argument of {TheName}. A title goes in name, and a text field of the record in fields.";
        }

        // The record is saved in a unit of work of its own, so that one that is refused half way leaves nothing behind.
        // What this message changed before is written first.
        var session = services.GetRequiredService<ISession>();

        await session.SaveChangesAsync(cancellationToken);

        var (id, problem) = await UnitOfWork.RunAsync(services, async scoped =>
        {
            var (savedId, refusal) = await SaveAsync(scoped, arguments, caller, cancellationToken);

            if (refusal is not null)
            {
                await scoped.GetRequiredService<ISession>().CancelAsync();
            }

            return (savedId, refusal);
        });

        // What was read before the save is out of date for the rest of the message.
        services.GetService<IContentManagerSession>()?.Clear();

        if (problem is not null)
        {
            return Refuse(problem);
        }

        var item = await services.GetRequiredService<IContentManager>().GetAsync(id, VersionOptions.Latest);

        return AIModuleTools.Json(new
        {
            message = AIModuleTools.ReadString(arguments, "id") is null ? "The record was created." : "The record was changed.",
            published = item.Published,
            record = (await CrmRecordDescriber.DescribeAsync(services, [item], caller, cancellationToken))[0],
        });
    }

    private static async Task<(string Id, string Problem)> SaveAsync(IServiceProvider services, AIFunctionArguments arguments, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var contentManager = services.GetRequiredService<IContentManager>();
        var id = AIModuleTools.ReadString(arguments, "id");
        var isNew = id is null;
        var publish = true;
        ContentItem item;

        if (isNew)
        {
            var (contentType, problem) = await FindTypeAsync(services.GetRequiredService<CrmRecordTypes>(), arguments);

            if (problem is not null)
            {
                return (null, problem);
            }

            item = await contentManager.NewAsync(contentType);
            item.Owner = UserIdOf(caller);
            item.Author = caller.Identity?.Name;
        }
        else
        {
            var latest = await contentManager.GetAsync(id, VersionOptions.Latest);

            if (latest is null)
            {
                return (null, $"no record has the ID '{id}'.");
            }

            // Publishing would also publish what somebody else has not finished.
            if (!latest.Published && await contentManager.GetAsync(id, VersionOptions.Published) is not null)
            {
                return (null, "the record has a draft with changes that are not published yet. Publish or discard the draft on the record's page first.");
            }

            publish = latest.Published;
            item = await contentManager.GetAsync(id, VersionOptions.DraftRequired);
        }

        var definition = await services.GetRequiredService<IContentDefinitionManager>().GetTypeDefinitionAsync(item.ContentType);
        var errors = new List<string>();

        await PlaceInAccountAsync(services, arguments, item, definition, isNew, errors);
        SetNameAndFields(arguments, item, definition, errors);
        await new CrmRecordChanges(arguments, caller).ApplyAsync(services, item, definition, errors, cancellationToken);

        if (errors.Count > 0)
        {
            return (null, string.Join(" ", errors.Distinct(StringComparer.Ordinal)));
        }

        if (isNew)
        {
            await contentManager.CreateAsync(item, VersionOptions.Draft);
        }
        else
        {
            await contentManager.UpdateAsync(item);
        }

        var validation = await contentManager.ValidateAsync(item);

        if (!validation.Succeeded)
        {
            return (null, string.Join(" ", validation.Errors.Select(error => error.ErrorMessage)));
        }

        if (publish)
        {
            await contentManager.PublishAsync(item);
        }
        else
        {
            await contentManager.SaveDraftAsync(item);
        }

        return (item.ContentItemId, null);
    }

    private static async Task PlaceInAccountAsync(IServiceProvider services, AIFunctionArguments arguments, ContentItem item, ContentTypeDefinition definition, bool isNew, List<string> errors)
    {
        if (AIModuleTools.ReadString(arguments, "accountId") is not { } accountId)
        {
            return;
        }

        if (!isNew)
        {
            errors.Add("a record is placed in an account when it is created, and isn't moved to another one from here.");

            return;
        }

        var account = await services.GetRequiredService<IContentManager>().GetAsync(accountId, VersionOptions.Published);

        var isAccountChild = CoreRecordKinds.IsAccountChild(definition);

        if (account is null || !isAccountChild || await services.GetRequiredService<CrmRecordTypes>().FindKindAsync(account.ContentType) != CrmRecordTypes.Account)
        {
            errors.Add(isAccountChild ? $"no account has the ID '{accountId}'." : "a lead belongs to no account. Give its company instead.");

            return;
        }

        item.Alter<ContainedPart>(part =>
        {
            part.ListContentItemId = account.ContentItemId;
            part.ListContentType = account.ContentType;
        });
    }

    private static void SetNameAndFields(AIFunctionArguments arguments, ContentItem item, ContentTypeDefinition definition, List<string> errors)
    {
        // The type's own part holds the fields added to the type itself, such as FirstName and LastName.
        var ownFields = (definition.Parts.FirstOrDefault(part => part.Name == definition.Name)?.PartDefinition.Fields ?? [])
            .Where(field => field.FieldDefinition.Name == nameof(TextField))
            .ToArray();

        if (AIModuleTools.ReadString(arguments, "name") is { } name)
        {
            var titlePart = definition.Parts.FirstOrDefault(part => part.PartDefinition.Name == nameof(TitlePart));

            if (titlePart?.GetSettings<TitlePartSettings>().Options is TitlePartOptions.GeneratedDisabled or TitlePartOptions.GeneratedHidden)
            {
                errors.Add($"the name is made from the record's fields, so give those in fields: {string.Join(", ", ownFields.Select(field => field.Name))}.");
            }
            else
            {
                item.DisplayText = name;

                if (titlePart is not null)
                {
                    item.Alter<TitlePart>(part => part.Title = name);
                }
            }
        }

        if (!AIModuleTools.TryReadObject(arguments, "fields", out var fields) || fields is null)
        {
            return;
        }

        foreach (var (fieldName, value) in fields)
        {
            // Empty text means the model had nothing to give.
            if (value?.ToString()?.Trim() is not { Length: > 0 } text)
            {
                continue;
            }

            var field = ownFields.FirstOrDefault(entry => string.Equals(entry.Name, fieldName, StringComparison.OrdinalIgnoreCase));

            if (field is null)
            {
                errors.Add($"'{fieldName}' is not a text field of the type {definition.Name}. It has: {string.Join(", ", ownFields.Select(entry => entry.Name))}.");

                continue;
            }

            item.Alter<ContentPart>(definition.Name, part => part.Alter<TextField>(field.Name, textField => textField.Text = text));
        }
    }
}
