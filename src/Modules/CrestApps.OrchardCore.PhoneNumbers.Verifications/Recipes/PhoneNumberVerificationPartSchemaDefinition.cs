using CrestApps.OrchardCore.PhoneNumbers.Core.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.PhoneNumbers.Verifications.Recipes;

/// <summary>
/// Describes <see cref="PhoneNumberVerificationPart"/> to CrestApps Recipes.
/// </summary>
internal sealed class PhoneNumberVerificationPartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(PhoneNumberVerificationPart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => new JsonSchemaBuilder()
            .Type(SchemaValueType.Object)
            .AdditionalProperties(true);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "Stores phone number verification data on a content item (for example, a Contact). The full normalized provider response is retained so future providers can expose additional information without requiring schema changes.",
            (nameof(PhoneNumberVerificationPart.PhoneNumber), Text("The phone number submitted for verification.")),
            (nameof(PhoneNumberVerificationPart.NormalizedPhoneNumber), Text("The normalized phone number in E.164 format when available.")),
            (nameof(PhoneNumberVerificationPart.LastVerifiedUtc), UtcDateTime("The UTC timestamp of the most recent completed validity verification.", optional: true)),
            (nameof(PhoneNumberVerificationPart.LastVerifiedByUserId), Text("The identifier of the user who last triggered a verification. User identifiers are stored instead of usernames because usernames may change over time.")),
            (nameof(PhoneNumberVerificationPart.VerificationProvider), Text("The key of the provider that produced the stored verification result.")),
            (nameof(PhoneNumberVerificationPart.VerificationStatus), Choice<PhoneNumberVerificationStatus>("The normalized verification status.")),
            (nameof(PhoneNumberVerificationPart.VerificationResultJson), Text("The serialized, provider-agnostic verification result.")),
            (nameof(PhoneNumberVerificationPart.VerificationAttemptCount), WholeNumber("The number of verification attempts performed for this content item.")),
            (nameof(PhoneNumberVerificationPart.FailedAttemptCount), WholeNumber("The number of consecutive verification requests that failed because the request itself could not be completed (for example, a provider rate limit or HTTP error). This counter resets to zero whenever a verification request completes (valid or invalid).")),
            (nameof(PhoneNumberVerificationPart.LastError), Text("The error message from the most recent failed verification request, if any.")),
            (nameof(PhoneNumberVerificationPart.LastAttemptUtc), UtcDateTime("The UTC timestamp of the most recent verification attempt, whether it completed successfully or failed.", optional: true)),
            (nameof(PhoneNumberVerificationPart.NextVerificationDueUtc), UtcDateTime("The UTC timestamp when the next verification becomes due.", optional: true)));
}
