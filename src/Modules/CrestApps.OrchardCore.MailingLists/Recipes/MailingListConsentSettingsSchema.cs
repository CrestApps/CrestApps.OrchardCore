using CrestApps.Core.Security;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.MailingLists.Recipes;

/// <summary>
/// Describes <see cref="MailingListConsentSettings"/> for the Settings recipe step.
/// </summary>
internal sealed class MailingListConsentSettingsSchema : SiteSettingsSchemaBase
{
    /// <inheritdoc/>
    public override string Name => nameof(MailingListConsentSettings);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSchemaCore()
        => Record(
            "How mailing lists keep the proof of consent.",
            (nameof(MailingListConsentSettings.RemoteAddressMode), Choice<RemoteAddressStorageMode>("How the addresses of the sign-up and confirming requests are kept. Hashed by default.")));
}
