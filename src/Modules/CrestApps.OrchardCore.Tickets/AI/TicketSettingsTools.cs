using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Core.Emails;
using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Entities;
using OrchardCore.Settings;
using OrchardCore.Title.Models;

namespace CrestApps.OrchardCore.Tickets.AI;

internal sealed class SaveTicketFieldsTool() : TicketAITool("""
    "ticket":{"type":"string"},"subject":{"type":"string"},"fields":{"type":"object","description":"Use the Part.Field keys from getTicket, with scalar values."}
    """, "ticket")
{
    public const string TheName = "saveTicketFields";

    public override string Name => TheName;

    public override string Description => "Changes a ticket subject or its text, number, date and yes/no fields under the ticket lock. Read getTicket first.";

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var services = arguments.Services;
        var access = services.GetRequiredService<ITicketAccessService>();
        if (await FindVisibleAsync(arguments, user, cancellationToken) is not { } ticket ||
            !await access.CanAsync(user, ticket, TicketOperation.Edit, cancellationToken))
        {
            return "Choose a ticket you can edit.";
        }

        var subject = Text(arguments, "subject");
        var fields = arguments.TryGetValue("fields", out var raw) ? JsonSerializer.SerializeToNode(raw) as JsonObject : new JsonObject();
        if (fields == null || arguments.ContainsKey("subject") && subject == null || subject == null && fields.Count == 0 ||
            arguments.Keys.Any(k => !JsonSchema.GetProperty("properties").TryGetProperty(k, out _)))
        {
            return "Supply a nonempty subject or editable fields from getTicket.";
        }

        var result = await services.GetRequiredService<ITicketService>().EditAsync(ticket.ContentItemId, async current =>
        {
            if (!await access.CanAsync(user, current, TicketOperation.Edit, cancellationToken))
            {
                return false;
            }

            var candidate = JsonSerializer.SerializeToElement(current).Deserialize<ContentItem>();
            var allowed = await DefinitionsAsync(services, current);
            foreach (var (key, value) in fields)
            {
                if (!allowed.TryGetValue(key, out var field) || !Valid(field.Property, value))
                {
                    return false;
                }
            }

            void Apply(ContentItem item)
            {
                if (subject != null)
                {
                    item.DisplayText = subject;
                    item.Alter<TitlePart>(part => part.Title = subject);
                }

                foreach (var (key, value) in fields)
                {
                    var field = allowed[key];
                    var content = (JsonObject)item.Content;
                    content[field.Part] ??= new JsonObject();
                    content[field.Part][field.Name] ??= new JsonObject();
                    content[field.Part][field.Name][StoredIn(field.Property)] = Stored(field.Property, value);
                }
            }

            Apply(candidate);
            if (!(await services.GetRequiredService<IContentManager>().ValidateAsync(candidate)).Succeeded)
            {
                return false;
            }

            Apply(current);
            return true;
        }, TicketActor.User(user.FindFirstValue(ClaimTypes.NameIdentifier), user.Identity?.Name), cancellationToken);

        return result.Succeeded ? "Ticket fields saved." : string.Join(" ", result.Errors);
    }

    internal static bool Valid(string property, JsonNode value)
        => value == null || property switch
        {
            "Text" => value.GetValueKind() == JsonValueKind.String,
            "Value" => value.GetValueKind() == JsonValueKind.Number && decimal.TryParse(value.ToJsonString(),
                System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _),
            "Date" => value.GetValueKind() == JsonValueKind.String && DateOnly.TryParseExact(value.GetValue<string>(), "yyyy-MM-dd",
                System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out _),
            "Boolean" => value.GetValueKind() is JsonValueKind.True or JsonValueKind.False,
            _ => false,
        };

    internal static async Task<object> FieldsAsync(IServiceProvider services, ContentItem item)
    {
        var content = (JsonObject)item.Content;
        return (await DefinitionsAsync(services, item)).ToDictionary(pair => pair.Key, pair => new
        {
            type = pair.Value.Property,
            value = Shown(pair.Value.Property, content[pair.Value.Part]?[pair.Value.Name]?[StoredIn(pair.Value.Property)] as JsonValue),
        });
    }

    // Date and yes/no fields keep their value in "Value", as a number field does.
    private static string StoredIn(string property)
        => property is "Boolean" or "Date" ? "Value" : property;

    private static JsonNode Stored(string property, JsonNode value)
        => property == "Date" && value != null
            ? JsonValue.Create(DateTime.ParseExact(value.GetValue<string>(), "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture))
            : value?.DeepClone();

    // A date is shown as it is given: the day alone, without a time.
    private static JsonValue Shown(string property, JsonValue value)
        => property == "Date" && value != null && value.TryGetValue<DateTime>(out var date)
            ? JsonValue.Create(date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture))
            : value;

    private static async Task<Dictionary<string, (string Part, string Name, string Property)>> DefinitionsAsync(IServiceProvider services, ContentItem item)
    {
        var fields = new Dictionary<string, (string, string, string)>(StringComparer.Ordinal);
        var manager = services.GetService<IContentDefinitionManager>();
        if (manager == null || await manager.GetTypeDefinitionAsync(item.ContentType) is not { } definition)
        {
            return fields;
        }

        foreach (var part in definition.Parts.Where(p => p.PartDefinition.Name == item.ContentType))
        {
            foreach (var field in part.PartDefinition.Fields)
            {
                var property = field.FieldDefinition.Name switch
                {
                    "TextField" => "Text",
                    "NumericField" => "Value",
                    "BooleanField" => "Boolean",
                    "DateField" => "Date",
                    _ => null,
                };
                if (property != null)
                {
                    fields.Add($"{part.Name}.{field.Name}", (part.Name, field.Name, property));
                }
            }
        }

        return fields;
    }
}

internal sealed class SetAgreementTicketTermsTool() : TicketAITool("""
    "agreementId":{"type":"string"},"coversTickets":{"type":"boolean"},"deskIds":{"type":"array","items":{"type":"string"}},
    "ticketTypes":{"type":"array","items":{"type":"string"}},"serviceLevelPolicyId":{"type":"string"}
    """, "agreementId", "coversTickets")
{
    public const string TheName = "setAgreementTicketTerms";

    public override string Name => TheName;

    public override string Description => "Replaces all ticket coverage terms for an agreement. Empty desk and type lists cover all. Set coversTickets false to remove ticket coverage.";

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var services = arguments.Services;
        if (!await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(user, AgreementsPermissions.ManageAgreements))
        {
            return "You cannot manage agreements.";
        }

        var manager = services.GetRequiredService<IAgreementManager>();
        if (Text(arguments, "agreementId") is not { } id || !bool.TryParse(Text(arguments, "coversTickets"), out var covers) ||
            arguments.Keys.Any(k => !JsonSchema.GetProperty("properties").TryGetProperty(k, out _)) ||
            await manager.FindByIdAsync(id, cancellationToken) is not { } agreement)
        {
            return "Supply an agreement id and whether it covers tickets.";
        }

        var copy = JsonSerializer.SerializeToElement(agreement).Deserialize<Agreement>();
        if (covers)
        {
            if (!TryList(arguments, "deskIds", out var desks) || !TryList(arguments, "ticketTypes", out var types))
            {
                return "Supply lists of desk ids and ticket types.";
            }

            copy.Put(new TicketAgreementTerms { DeskIds = desks, TicketTypes = types, ServiceLevelPolicyId = Text(arguments, "serviceLevelPolicyId") });
        }
        else
        {
            copy.Properties.Remove(nameof(TicketAgreementTerms));
        }

        var validation = await manager.ValidateAsync(copy, cancellationToken);
        if (!validation.Succeeded)
        {
            return string.Join(" ", validation.Errors.Select(e => e.ErrorMessage));
        }

        if (covers)
        {
            agreement.Put(copy.GetOrCreate<TicketAgreementTerms>());
        }
        else
        {
            agreement.Properties.Remove(nameof(TicketAgreementTerms));
        }

        await manager.UpdateAsync(agreement, null, cancellationToken);
        return Json(new { agreementId = id, coversTickets = covers });
    }

    private static bool TryList(AIFunctionArguments arguments, string key, out List<string> values)
    {
        values = [];
        if (!arguments.TryGetValue(key, out var raw))
        {
            return true;
        }

        var array = JsonSerializer.SerializeToElement(raw);
        if (array.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        foreach (var item in array.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(item.GetString()))
            {
                return false;
            }

            values.Add(item.GetString());
        }

        return true;
    }
}

internal sealed class SaveTicketEmailTemplatesTool() : TicketAITool("""
    "layout":{"type":"string"},"templates":{"type":"array","items":{"type":"object","properties":{
    "kind":{"type":"string"},"isEnabled":{"type":"boolean"},"subject":{"type":"string"},"body":{"type":"string"}},
    "required":["kind","isEnabled","body"],"additionalProperties":false}}
    """)
{
    public const string TheName = "saveTicketEmailTemplates";

    public override string Name => TheName;

    public override string Description => "List available ticket email kinds with no arguments. Supply a Liquid layout or complete templates for selected kinds. Omitted kinds stay unchanged.";

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var services = arguments.Services;
        if (!await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(user, TicketsPermissions.ManageTicketSettings))
        {
            return "You cannot change ticket email settings.";
        }

        var kinds = services.GetRequiredService<IOptions<TemplatedEmailOptions>>().Value.GetKinds(TicketsConstants.EmailGroup).ToList();
        var siteService = services.GetRequiredService<ISiteService>();
        var site = await siteService.LoadSiteSettingsAsync();
        var settings = site.GetOrCreate<TicketEmailSettings>();
        if (arguments.Count == 0)
        {
            return Json(new { kinds = kinds.Select(k => k.Name), settings.Layout, settings.Templates });
        }

        if (arguments.Keys.Any(k => !JsonSchema.GetProperty("properties").TryGetProperty(k, out _)))
        {
            return "Supply only layout and templates.";
        }

        var model = new TemplatedEmailTemplatesEditorViewModel { Layout = arguments.ContainsKey("layout") ? Text(arguments, "layout") : settings.Layout };
        var changed = new HashSet<string>(StringComparer.Ordinal);
        if (arguments.TryGetValue("templates", out var raw))
        {
            var rows = JsonSerializer.SerializeToElement(raw);
            if (rows.ValueKind != JsonValueKind.Array)
            {
                return "Supply a list of templates.";
            }

            foreach (var row in rows.EnumerateArray())
            {
                if (row.ValueKind != JsonValueKind.Object || !row.TryGetProperty("kind", out var name) || name.ValueKind != JsonValueKind.String ||
                    !kinds.Any(k => k.Name == name.GetString()) || !changed.Add(name.GetString()) ||
                    !row.TryGetProperty("isEnabled", out var enabled) || enabled.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ||
                    !row.TryGetProperty("body", out var body) || body.ValueKind != JsonValueKind.String ||
                    row.TryGetProperty("subject", out var subject) && subject.ValueKind != JsonValueKind.String ||
                    row.EnumerateObject().Any(p => p.Name is not ("kind" or "isEnabled" or "body" or "subject")))
                {
                    return "Give each known kind once with isEnabled, body and optionally subject.";
                }

                model.Templates.Add(row.Deserialize<TemplatedEmailTemplateEditorEntry>(JsonOptions));
            }
        }

        var edit = TemplatedEmailTemplatesEditor.Apply(model, kinds, settings.Templates);
        if (edit.Errors.Count != 0)
        {
            return string.Join(" ", edit.Errors.Select(e => e.Value));
        }

        settings.Layout = edit.Layout;
        settings.Templates ??= new(StringComparer.Ordinal);
        foreach (var key in changed)
        {
            settings.Templates[key] = edit.Templates[key];
        }

        site.Put(settings);
        await siteService.UpdateSiteSettingsAsync(site);
        return Json(new { saved = true, changed });
    }
}
