using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using CrestApps.OrchardCore.Tickets.Models;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Tickets.Recipes;

/// <summary>
/// Describes <see cref="TicketEmailSettings"/> for the Settings recipe step.
/// </summary>
internal sealed class TicketEmailSettingsSchema : SiteSettingsSchemaBase
{
    /// <inheritdoc/>
    public override string Name => nameof(TicketEmailSettings);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSchemaCore()
        => Record(
            "The site's own templates of the e-mails sent to ticket requesters (received, reply, solved, rating) and a layout around them.",
            (nameof(TicketEmailSettings.Layout), Text("The HTML around every ticket e-mail, with {{ Content }} where the e-mail goes.")),
            (nameof(TicketEmailSettings.Templates), MapOf(Record(
                "A site's template of one email: a subject and a body with Liquid, used when it's on.",
                (nameof(TemplatedEmailTemplate.IsEnabled), Flag("Whether the template is used.")),
                (nameof(TemplatedEmailTemplate.Subject), Text("The subject, with Liquid; the email's own when empty.")),
                (nameof(TemplatedEmailTemplate.Body), Text("The body, as HTML with Liquid; {{ Content }} is the email as the site would send it."))), "The templates, by kind: ticket-received, ticket-reply, ticket-solved or ticket-rating.")));
}
