using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Managements.Services;
using CrestApps.OrchardCore.PhoneNumbers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentFields.Fields;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Contents;
using OrchardCore.Modules;
using OrchardCore.Title.Models;
using YesSql;

namespace CrestApps.OrchardCore.Omnichannel.Managements.AI;

/// <summary>
/// Creates or changes a CRM contact, lead or opportunity with the rules of its editors, which the generic content tool
/// skips: a converted lead is saved only by someone who may correct it, and never with a new status; a lead takes a
/// status other than the converted one; an opportunity takes a stage of its own type, a probability from 0 to 100, and
/// the new stage's default probability when its stage changes (all through <see cref="CrmRecordEditRules"/>); a
/// contact's time zone is required when its type says so, and its do-not-contact flags are only ever set here, never
/// cleared. Phone numbers and e-mail addresses are added through <see cref="IContactMethodsWriter"/>. It needs Edit
/// content on the record (and Publish content to publish), as the content editor does, and List content, as the CRM lists do.
/// </summary>
internal sealed class SaveCrmRecordTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "saveCrmRecord";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "contentItemId": {
          "type": "string",
          "description": "The record to change, from listCrmRecords. Leave out to create one."
        },
        "contentType": {
          "type": "string",
          "description": "To create a record: its content type, a lead, opportunity or contact type of the site (listCrmRecords returns contentType)."
        },
        "name": {
          "type": "string",
          "description": "The record's title."
        },
        "fields": {
          "type": "object",
          "additionalProperties": { "type": "string" },
          "description": "Text fields of the record's own type by name, such as FirstName, LastName or JobTitle. An empty text clears one."
        },
        "lead": {
          "type": "object",
          "properties": {
            "status": { "type": "string", "description": "The lead status, by name or ID; never the converted status." },
            "company": { "type": "string" },
            "listName": { "type": "string" },
            "rating": { "type": "string" },
            "source": { "type": "string", "description": "The lead source, by name or ID." },
            "owner": { "type": "string", "description": "The owner's user name or user ID." }
          },
          "additionalProperties": false
        },
        "opportunity": {
          "type": "object",
          "properties": {
            "stage": { "type": "string", "description": "A stage of this opportunity type, by name or ID. A new stage brings its default probability unless probability is given." },
            "probability": { "type": "integer", "minimum": 0, "maximum": 100 },
            "amount": { "type": "number" },
            "closeDate": { "type": "string", "description": "The expected close date, such as 2026-12-31." },
            "owner": { "type": "string", "description": "The owner's user name or user ID." },
            "primaryContactItemId": { "type": "string", "description": "The primary contact's content item ID." },
            "campaignId": { "type": "string", "description": "The campaign, from listRecords with the kind omnichannelCampaign." }
          },
          "additionalProperties": false
        },
        "contact": {
          "type": "object",
          "properties": {
            "timeZoneId": { "type": "string", "description": "An IANA time zone, such as America/Los_Angeles." },
            "doNotCall": { "type": "boolean", "description": "true to mark the person do-not-call. A flag is never cleared here." },
            "doNotSms": { "type": "boolean", "description": "true to mark the person do-not-text." },
            "doNotEmail": { "type": "boolean", "description": "true to mark the person do-not-e-mail." },
            "addPhoneNumbers": {
              "type": "array",
              "items": {
                "type": "object",
                "properties": {
                  "number": { "type": "string", "description": "With its country code, such as +17025550104." },
                  "type": { "type": "string", "description": "Cell, Home or Work. Defaults to Cell." }
                },
                "required": ["number"],
                "additionalProperties": false
              }
            },
            "addEmailAddresses": { "type": "array", "items": { "type": "string" } }
          },
          "additionalProperties": false
        },
        "draft": {
          "type": "boolean",
          "description": "Save without publishing. A new record is published unless this is true; a change to a published record publishes it."
        }
      },
      "required": [],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Creates or changes a CRM contact, lead or opportunity with its editors' rules: name and text fields, a lead's status, company, list, rating, source and owner, an opportunity's stage, probability, amount, close date, owner, primary contact and campaign, and a contact's time zone, do-not-contact flags (set only) and added phone numbers and e-mail addresses.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>()
    {
        ["Strict"] = false,
    };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;
        var caller = AIModuleTools.GetCaller(services);
        var authorizationService = services.GetRequiredService<IAuthorizationService>();

        // The CRM's lists need List content; each record is then checked with Edit content, as its editor is.
        if (caller is null || !await authorizationService.AuthorizeAsync(caller, CommonPermissions.ListContent))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        var contentManager = services.GetRequiredService<IContentManager>();
        var definitionManager = services.GetRequiredService<IContentDefinitionManager>();
        var typeProvider = services.GetRequiredService<OmnichannelContentTypeProvider>();
        var contentItemId = AIModuleTools.ReadString(arguments, "contentItemId");
        var isNew = contentItemId is null;
        var draft = arguments.TryGetValue("draft", out var draftValue) && IsTrue(draftValue);
        ContentItem item;

        if (isNew)
        {
            var contentType = AIModuleTools.ReadString(arguments, "contentType");

            if (contentType is null)
            {
                return "Nothing was saved: give contentItemId to change a record, or contentType to create one.";
            }

            if (!await IsCrmTypeAsync(typeProvider, contentType))
            {
                return $"Nothing was saved: '{contentType}' is not a lead, opportunity or contact type. listCrmRecords returns the content types of the records.";
            }

            item = await contentManager.NewAsync(contentType);
            item.Owner = caller.FindFirstValue(ClaimTypes.NameIdentifier);
            item.Author = caller.Identity?.Name;
        }
        else
        {
            var latest = await contentManager.GetAsync(contentItemId, VersionOptions.Latest);

            if (latest is null || !await IsCrmTypeAsync(typeProvider, latest.ContentType))
            {
                return $"Nothing was saved: no lead, opportunity or contact has the ID '{contentItemId}'. Find it with listCrmRecords.";
            }

            item = latest;
        }

        if (!await authorizationService.AuthorizeAsync(caller, CommonPermissions.EditContent, item) ||
            (!draft && (isNew || item.Published) && !await authorizationService.AuthorizeAsync(caller, CommonPermissions.PublishContent, item)))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        var definition = await definitionManager.GetTypeDefinitionAsync(item.ContentType);
        var session = services.GetRequiredService<ISession>();
        List<string> errors;

        // Asking for a draft of a published record whose type keeps no versions would take the record offline.
        if (!isNew && draft && item.Published && definition?.IsVersionable() == false)
        {
            return $"Nothing was saved: the type '{item.ContentType}' keeps no drafts, so a change to a published record is published at once. Leave draft out to make the change.";
        }

        if (!isNew)
        {
            // Asking for the draft makes a new version of a published record, so the changes are first tried on a copy
            // of the latest version: a refused change leaves no draft behind.
            errors = await ApplyAsync(services, arguments, CopyOf(item), definition, caller);

            if (errors.Count > 0)
            {
                return "Nothing was saved: " + string.Join(" ", errors.Distinct(StringComparer.Ordinal));
            }

            var wasPublished = item.Published;

            // The tool calls of one chat message share this session. Write what earlier calls saved first, so a change
            // refused below undoes only itself, and forget the items loaded before, which the session no longer tracks.
            await session.SaveChangesAsync(cancellationToken);
            services.GetService<IContentManagerSession>()?.Clear();

            item = await contentManager.GetAsync(contentItemId, VersionOptions.DraftRequired);
            draft = draft || !wasPublished;
        }

        errors = await ApplyAsync(services, arguments, item, definition, caller);

        if (errors.Count > 0)
        {
            return "Nothing was saved: " + string.Join(" ", errors.Distinct(StringComparer.Ordinal));
        }

        if (isNew)
        {
            var created = await contentManager.ValidateAsync(item);

            if (!created.Succeeded)
            {
                return "Nothing was saved: " + string.Join(" ", created.Errors.Select(error => error.ErrorMessage));
            }

            await contentManager.CreateAsync(item, VersionOptions.Draft);
        }
        else
        {
            await contentManager.UpdateAsync(item);

            var updated = await contentManager.ValidateAsync(item);

            if (!updated.Succeeded)
            {
                await session.ResetAsync();
                services.GetService<IContentManagerSession>()?.Clear();

                return "Nothing was saved: " + string.Join(" ", updated.Errors.Select(error => error.ErrorMessage));
            }
        }

        if (draft)
        {
            await contentManager.SaveDraftAsync(item);
        }
        else
        {
            await contentManager.PublishAsync(item);
        }

        // Later tools of the same message read the record from the database.
        await session.FlushAsync(cancellationToken);

        return AIModuleTools.Json(new
        {
            saved = new
            {
                contentItemId = item.ContentItemId,
                contentType = item.ContentType,
                name = item.DisplayText,
                published = !draft,
                created = isNew,
            },
        });
    }

    private static async Task<List<string>> ApplyAsync(IServiceProvider services, AIFunctionArguments arguments, ContentItem item, ContentTypeDefinition definition, ClaimsPrincipal caller)
    {
        var errors = new List<string>();

        await ApplyNameAndFieldsAsync(arguments, item, definition, errors);
        await ApplyLeadAsync(services, arguments, item, caller, errors);
        await ApplyOpportunityAsync(services, arguments, item, definition, errors);
        await ApplyContactAsync(services, arguments, item, definition, errors);

        return errors;
    }

    // A detached copy of a version, so trying the changes changes nothing that is stored or tracked.
    private static ContentItem CopyOf(ContentItem item)
        => item.Clone();

    private static async Task<bool> IsCrmTypeAsync(OmnichannelContentTypeProvider typeProvider, string contentType)
        => (await typeProvider.GetContactContentTypesAsync()).Contains(contentType) ||
            (await typeProvider.GetOpportunityContentTypesAsync()).Contains(contentType);

    private static Task ApplyNameAndFieldsAsync(AIFunctionArguments arguments, ContentItem item, ContentTypeDefinition definition, List<string> errors)
    {
        var name = AIModuleTools.ReadString(arguments, "name");

        if (name is not null)
        {
            item.DisplayText = name;

            if (definition.Parts.Any(part => part.Name == nameof(TitlePart)))
            {
                item.Alter<TitlePart>(part => part.Title = name);
            }
        }

        if (!AIModuleTools.TryReadObject(arguments, "fields", out var fields) || fields is null)
        {
            return Task.CompletedTask;
        }

        // The type's own part holds the fields added to the type itself, such as FirstName and LastName.
        var ownPart = definition.Parts.FirstOrDefault(part => part.Name == definition.Name);

        foreach (var (fieldName, value) in fields)
        {
            var field = ownPart?.PartDefinition.Fields.FirstOrDefault(entry => string.Equals(entry.Name, fieldName, StringComparison.OrdinalIgnoreCase));

            if (field is null || field.FieldDefinition.Name != nameof(TextField))
            {
                errors.Add($"'{fieldName}' is not a text field of the type {definition.Name}.");

                continue;
            }

            var text = value is JsonValue json && json.TryGetValue<string>(out var given) ? given : value?.ToString();

            item.Alter<ContentPart>(definition.Name, part => part.Alter<TextField>(field.Name, textField => textField.Text = string.IsNullOrWhiteSpace(text) ? null : text.Trim()));
        }

        return Task.CompletedTask;
    }

    private static async Task ApplyLeadAsync(IServiceProvider services, AIFunctionArguments arguments, ContentItem item, ClaimsPrincipal caller, List<string> errors)
    {
        var hasLeadValues = AIModuleTools.TryReadObject(arguments, "lead", out var values) && values is not null;

        if (!item.TryGet<LeadPart>(out var part))
        {
            if (hasLeadValues)
            {
                errors.Add("lead is given, but the record is not a lead.");
            }

            return;
        }

        var rules = services.GetRequiredService<CrmRecordEditRules>();
        var refusal = await rules.CheckConvertedLeadAsync(part, caller);

        if (refusal is not null)
        {
            errors.Add(refusal.Value);

            return;
        }

        if (!hasLeadValues)
        {
            return;
        }

        if (part.IsConverted && values.ContainsKey("status"))
        {
            errors.Add("A converted lead keeps its converted status.");

            return;
        }

        if (AIModuleTools.TryReadText(values, "status", out var status) && status is not null)
        {
            var statusId = await LeadListTermPredicates.ResolveCatalogIdAsync<LeadStatus>(status, services);
            var statusError = await rules.SetLeadStatusAsync(part, statusId);

            if (statusError is not null)
            {
                errors.Add(statusError.Value);
            }
        }

        SetText(values, "company", text => part.Company = new TextField { Text = text });
        SetText(values, "listName", text => part.ListName = new TextField { Text = text });
        SetText(values, "rating", text => part.Rating = new TextField { Text = text });

        if (AIModuleTools.TryReadText(values, "source", out var source) && source is not null)
        {
            var sourceId = await services.GetRequiredService<LeadSourceProvider>().FindIdAsync(source);

            if (sourceId is null)
            {
                errors.Add($"no lead source is named '{source}'.");
            }
            else
            {
                part.Source = new ContentPickerField { ContentItemIds = [sourceId] };
            }
        }

        if (AIModuleTools.TryReadText(values, "owner", out var owner) && owner is not null)
        {
            var user = await ActivityArguments.FindUserAsync(services, owner);

            if (user is null)
            {
                errors.Add($"no user has the ID or user name '{owner}'.");
            }
            else
            {
                part.Owner = new UserPickerField { UserIds = [user.Value.Id] };
            }
        }

        part.Apply();
    }

    private static async Task ApplyOpportunityAsync(IServiceProvider services, AIFunctionArguments arguments, ContentItem item, ContentTypeDefinition definition, List<string> errors)
    {
        if (!AIModuleTools.TryReadObject(arguments, "opportunity", out var values) || values is null)
        {
            return;
        }

        if (!item.TryGet<OpportunityPart>(out var part))
        {
            errors.Add("opportunity is given, but the record is not an opportunity.");

            return;
        }

        AIModuleTools.TryReadInt(values, "probability", out var probability);
        var stageId = part.StageId;

        if (AIModuleTools.TryReadText(values, "stage", out var stage) && stage is not null)
        {
            stageId = await LeadListTermPredicates.ResolveCatalogIdAsync<OpportunityStage>(stage, services);
        }

        if (stageId != part.StageId || values.ContainsKey("probability"))
        {
            var stageErrors = await services.GetRequiredService<CrmRecordEditRules>().SetOpportunityStageAsync(
                part,
                definition,
                stageId,
                values.ContainsKey("probability") ? probability : part.Probability,
                probabilityTyped: values.ContainsKey("probability"));

            errors.AddRange(stageErrors.Select(error => error.Message.Value));
        }

        if (values.TryGetPropertyValue("amount", out var amountNode) && amountNode is JsonValue amountValue)
        {
            if (amountValue.TryGetValue<decimal>(out var amount) ||
                (amountValue.TryGetValue<string>(out var amountText) && decimal.TryParse(amountText, NumberStyles.Number, CultureInfo.InvariantCulture, out amount)))
            {
                part.Amount = new NumericField { Value = amount };
            }
            else
            {
                errors.Add("amount must be a number.");
            }
        }

        if (AIModuleTools.TryReadText(values, "closeDate", out var closeDate) && closeDate is not null)
        {
            if (DateTime.TryParse(closeDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            {
                part.CloseDate = new DateField { Value = date.Date };
            }
            else
            {
                errors.Add("closeDate must be a date such as 2026-12-31.");
            }
        }

        if (AIModuleTools.TryReadText(values, "owner", out var owner) && owner is not null)
        {
            var user = await ActivityArguments.FindUserAsync(services, owner);

            if (user is null)
            {
                errors.Add($"no user has the ID or user name '{owner}'.");
            }
            else
            {
                part.Owner = new UserPickerField { UserIds = [user.Value.Id] };
            }
        }

        if (AIModuleTools.TryReadText(values, "primaryContactItemId", out var contactId) && contactId is not null)
        {
            var contact = await services.GetRequiredService<IContentManager>().GetAsync(contactId, VersionOptions.Latest);

            if (contact is null || !contact.Has<OmnichannelContactPart>())
            {
                errors.Add($"no contact has the ID '{contactId}'.");
            }
            else
            {
                part.PrimaryContact = new ContentPickerField { ContentItemIds = [contactId] };
            }
        }

        if (values.ContainsKey("campaignId") && AIModuleTools.TryReadText(values, "campaignId", out var campaignId))
        {
            part.CampaignId = string.IsNullOrWhiteSpace(campaignId) ? null : campaignId.Trim();
        }

        part.Apply();
    }

    private static async Task ApplyContactAsync(IServiceProvider services, AIFunctionArguments arguments, ContentItem item, ContentTypeDefinition definition, List<string> errors)
    {
        var hasValues = AIModuleTools.TryReadObject(arguments, "contact", out var values) && values is not null;

        if (!item.TryGet<OmnichannelContactPart>(out var part))
        {
            if (hasValues)
            {
                errors.Add("contact is given, but the record is not a contact or lead.");
            }

            return;
        }

        if (!hasValues)
        {
            return;
        }

        var settings = definition.Parts.FirstOrDefault(entry => entry.PartDefinition.Name == nameof(OmnichannelContactPart))?.GetSettings<OmnichannelContactPartSettings>()
            ?? new OmnichannelContactPartSettings();

        if (values.ContainsKey("timeZoneId") && AIModuleTools.TryReadText(values, "timeZoneId", out var timeZoneId))
        {
            part.TimeZoneId = TimeZoneIds.Normalize(timeZoneId);

            if (!string.IsNullOrWhiteSpace(timeZoneId) && part.TimeZoneId is null)
            {
                errors.Add($"'{timeZoneId}' is not a time zone such as America/Los_Angeles.");
            }
        }

        if (!settings.AutoDetectTimeZone && settings.RequireTimeZone && string.IsNullOrEmpty(part.TimeZoneId))
        {
            errors.Add("The contact time zone is required.");
        }

        var utcNow = services.GetRequiredService<IClock>().UtcNow;

        foreach (var (flag, current, set) in new (string, bool, Action)[]
        {
            ("doNotCall", part.DoNotCall, () => part.SetDoNotCall(true, utcNow)),
            ("doNotSms", part.DoNotSms, () => part.SetDoNotSms(true, utcNow)),
            ("doNotEmail", part.DoNotEmail, () => part.SetDoNotEmail(true, utcNow)),
        })
        {
            if (!AIModuleTools.TryReadBool(values, flag, out var value) || value is null)
            {
                continue;
            }

            if (value == true)
            {
                set();
            }
            else if (current)
            {
                errors.Add($"{flag} is not cleared from chat: a person is contacted again only with their consent, so clear it on the record's page.");
            }
        }

        part.Apply();

        var writer = services.GetRequiredService<IContactMethodsWriter>();

        if (values["addPhoneNumbers"] is JsonArray phoneNumbers)
        {
            var phoneService = services.GetRequiredService<IPhoneNumberService>();

            foreach (var entry in phoneNumbers.OfType<JsonObject>())
            {
                AIModuleTools.TryReadText(entry, "number", out var number);
                AIModuleTools.TryReadText(entry, "type", out var type);

                if (string.IsNullOrWhiteSpace(number) || !phoneService.TryParse(number, null, out var parsedNumber))
                {
                    errors.Add($"'{number}' is not a phone number with its country code, such as +17025550104.");

                    continue;
                }

                if (!await writer.TryAddPhoneNumberAsync(item, new ContactPhoneNumber { PhoneNumber = parsedNumber.Value, Type = string.IsNullOrWhiteSpace(type) ? ContactPhoneTypes.Cell : type.Trim() }))
                {
                    errors.Add($"the phone number '{parsedNumber.Value}' could not be added to this record.");
                }
            }
        }

        if (values["addEmailAddresses"] is JsonArray emails)
        {
            foreach (var email in emails.Select(node => node?.GetValue<string>()).Where(email => !string.IsNullOrWhiteSpace(email)))
            {
                if (!await writer.TryAddEmailAddressAsync(item, email.Trim()))
                {
                    errors.Add($"the e-mail address '{email}' could not be added to this record.");
                }
            }
        }
    }

    private static void SetText(JsonObject values, string key, Action<string> set)
    {
        if (values.ContainsKey(key) && AIModuleTools.TryReadText(values, key, out var text))
        {
            set(string.IsNullOrWhiteSpace(text) ? null : text.Trim());
        }
    }

    private static bool IsTrue(object value)
        => value switch
        {
            bool flag => flag,
            JsonElement { ValueKind: JsonValueKind.True } => true,
            JsonElement { ValueKind: JsonValueKind.String } element => bool.TryParse(element.GetString(), out var parsed) && parsed,
            string text => bool.TryParse(text, out var parsed) && parsed,
            _ => false,
        };
}
