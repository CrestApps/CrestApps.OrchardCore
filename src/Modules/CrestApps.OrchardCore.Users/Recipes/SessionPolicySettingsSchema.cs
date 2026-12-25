using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using CrestApps.OrchardCore.Users.Models;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Users.Recipes;

/// <summary>
/// Describes <see cref="SessionPolicySettings"/> for the Settings recipe step.
/// </summary>
internal sealed class SessionPolicySettingsSchema : SiteSettingsSchemaBase
{
    /// <inheritdoc/>
    public override string Name => nameof(SessionPolicySettings);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSchemaCore()
        => Record(
            "How long people stay signed in, and the password and lockout rules. A 0 sets no limit, or keeps the default of ASP.NET Core Identity.",
            (nameof(SessionPolicySettings.IdleMinutes), WholeNumber("The minutes without a request after which a person signs in again, up to 1440; 0 for no limit.")),
            (nameof(SessionPolicySettings.AbsoluteHours), WholeNumber("The hours after signing in after which a person signs in again, however active, up to 720; 0 for no limit.")),
            (nameof(SessionPolicySettings.PasswordMinLength), WholeNumber("The fewest characters a new password may have, up to 128; 0 keeps the default.")),
            (nameof(SessionPolicySettings.PasswordMinUniqueChars), WholeNumber("The fewest different characters a new password must have; 0 keeps the default.")),
            (nameof(SessionPolicySettings.MaxFailedSignIns), WholeNumber("How many failed sign-ins in a row are allowed before the next one locks an account out, up to 100; 0 keeps the default.")),
            (nameof(SessionPolicySettings.LockoutMinutes), WholeNumber("How many minutes a locked-out account stays locked, up to 1440; 0 keeps the default.")));
}
