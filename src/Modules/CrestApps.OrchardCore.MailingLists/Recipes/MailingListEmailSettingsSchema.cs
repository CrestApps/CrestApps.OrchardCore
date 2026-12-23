using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.MailingLists.Recipes;

/// <summary>
/// Describes <see cref="MailingListEmailSettings"/> for the Settings recipe step.
/// </summary>
internal sealed class MailingListEmailSettingsSchema : SiteSettingsSchemaBase
{
    /// <inheritdoc/>
    public override string Name => nameof(MailingListEmailSettings);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSchemaCore()
        => Record(
            "The site's own templates of the mailing list e-mails (confirm, welcome, claim) and a layout around them.",
            (nameof(MailingListEmailSettings.Layout), Text("The HTML around every mailing list e-mail, with {{ Content }} where the e-mail goes.")),
            (nameof(MailingListEmailSettings.Templates), MapOf(Record(
                "A site's template of one email: a subject and a body with Liquid, used when it's on.",
                (nameof(TemplatedEmailTemplate.IsEnabled), Flag("Whether the template is used.")),
                (nameof(TemplatedEmailTemplate.Subject), Text("The subject, with Liquid; the email's own when empty.")),
                (nameof(TemplatedEmailTemplate.Body), Text("The body, as HTML with Liquid; {{ Content }} is the email as the site would send it."))), "The templates, by kind: mailing-list-confirm, mailing-list-welcome or mailing-list-claim.")));
}
