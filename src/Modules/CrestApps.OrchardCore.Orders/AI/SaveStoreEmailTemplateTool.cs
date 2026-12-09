using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Commerce.Emails;
using CrestApps.OrchardCore.Core.Emails;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Entities;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Orders.AI;

/// <summary>
/// Changes one of the store's email templates (Settings › Commerce › Emails), or the layout around them, as that page saves
/// it: the subject, body and layout must parse as the restricted Liquid the emails render with, and the kind must be one an
/// enabled feature registers. The other templates are kept as they are. It needs <c>ManageOrders</c>, as the page. The
/// settings page is also writable through <c>updateSiteSettings</c>, but that replaces the whole list of templates; this
/// tool changes one.
/// </summary>
internal sealed class SaveStoreEmailTemplateTool : OrdersAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "saveStoreEmailTemplate";

    private static readonly JsonElement _jsonSchema = Schema("""
        {
          "type": "object",
          "properties": {
            "kind": { "type": "string", "description": "The email's kind, such as an order confirmation. Leave it out to change only the layout; a refusal lists the kinds." },
            "enabled": { "type": "boolean", "description": "true to send the store's own template instead of the built-in email; false to go back to the built-in one." },
            "subject": { "type": "string", "description": "The subject, in Liquid; empty for the built-in subject." },
            "body": { "type": "string", "description": "The body, in Liquid (HTML); {{ Content }} places the built-in body. Empty for the built-in body." },
            "layout": { "type": "string", "description": "The layout around every email, in Liquid, with {{ Content }} where the email goes; empty for none." }
          },
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Changes one of the store's email templates (on or off, subject and body in Liquid), or the layout around them, with the email settings page's checks.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var options = services.GetRequiredService<IOptions<CommerceEmailOptions>>().Value;
        var kind = ReadString(arguments, "kind");
        var hasLayout = arguments.ContainsKey("layout");

        if (kind is null && !hasLayout)
        {
            return $"Nothing was saved: give the kind of the email to change, or the layout. The kinds are: {string.Join(", ", options.Kinds.Select(item => item.Name))}.";
        }

        if (kind is not null && !options.HasKind(kind))
        {
            return $"Nothing was saved: '{kind}' is not an email kind of this store. The kinds are: {string.Join(", ", options.Kinds.Select(item => item.Name))}.";
        }

        var subject = arguments.ContainsKey("subject") ? ReadRaw(arguments, "subject") : null;
        var body = arguments.ContainsKey("body") ? ReadRaw(arguments, "body") : null;
        var layout = hasLayout ? ReadRaw(arguments, "layout") : null;

        // A template that doesn't parse is refused, so a typo is found here and not when an order is paid.
        foreach (var (field, liquid) in new[] { ("subject", subject), ("body", body), ("layout", layout) })
        {
            if (!string.IsNullOrWhiteSpace(liquid) && !LiquidTemplatedEmailTemplates.TryValidate(liquid, out var error))
            {
                return $"Nothing was saved: the {field}'s Liquid doesn't parse: {error}";
            }
        }

        var siteService = services.GetRequiredService<ISiteService>();
        var site = await siteService.LoadSiteSettingsAsync();
        var settings = site.As<OrderEmailTemplateSettings>() ?? new OrderEmailTemplateSettings();
        var templates = new Dictionary<string, CommerceEmailTemplate>(settings.Templates ?? [], StringComparer.Ordinal);
        CommerceEmailTemplate template = null;

        if (kind is not null)
        {
            var stored = templates.TryGetValue(kind, out var existing) ? existing : new CommerceEmailTemplate { Body = "{{ Content }}" };

            template = new CommerceEmailTemplate
            {
                IsEnabled = ReadBool(arguments, "enabled") ?? stored.IsEnabled,
                Subject = arguments.ContainsKey("subject") ? (string.IsNullOrWhiteSpace(subject) ? null : subject.Trim()) : stored.Subject,
                Body = arguments.ContainsKey("body") ? (string.IsNullOrWhiteSpace(body) ? null : body) : stored.Body,
            };
            templates[kind] = template;
        }

        settings.Templates = templates;

        if (hasLayout)
        {
            settings.Layout = string.IsNullOrWhiteSpace(layout) ? null : layout;
        }

        site.Put(settings);
        await siteService.UpdateSiteSettingsAsync(site);

        return Json(new
        {
            kind,
            enabled = template?.IsEnabled,
            subject = template?.Subject,
            bodyLength = template?.Body?.Length,
            layoutSet = !string.IsNullOrWhiteSpace(settings.Layout),
            message = kind is null
                ? "The email layout was saved."
                : template.IsEnabled
                    ? $"The '{kind}' email now uses the store's template."
                    : $"The '{kind}' template was saved; it is off, so the built-in email is sent.",
        });
    }

    // Liquid keeps its white space, so a text is read as given.
    private static string ReadRaw(AIFunctionArguments arguments, string name)
        => ReadJson(arguments, name) is { ValueKind: JsonValueKind.String } element ? element.GetString() : null;
}
