using CrestApps.Core.Security;
using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using CrestApps.OrchardCore.Signatures.Models;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Signatures.Recipes;

/// <summary>
/// Describes <see cref="SignatureSettings"/> for the Settings recipe step.
/// </summary>
internal sealed class SignatureSettingsSchema : SiteSettingsSchemaBase
{
    /// <inheritdoc/>
    public override string Name => nameof(SignatureSettings);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSchemaCore()
        => Record(
            "How the evidence of a signature keeps network addresses, the consent text shown above every signature and its version, and how long a signing link works.",
            (nameof(SignatureSettings.RemoteAddressMode), Choice<RemoteAddressStorageMode>("How the evidence keeps the network address a person signed from. Hashed by default.")),
            (nameof(SignatureSettings.ConsentText), Text("The consent text shown above every signature, or empty for the built-in text.")),
            (nameof(SignatureSettings.ConsentTextVersion), WholeNumber("The version of the consent text. Raise it when the text changes: the evidence keeps the version shown.")),
            (nameof(SignatureSettings.LinkLifetimeDays), WholeNumber("How many days a signing link works when its request does not say.")));
}
