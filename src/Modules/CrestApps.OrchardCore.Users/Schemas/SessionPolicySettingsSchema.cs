using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using CrestApps.OrchardCore.Users.Models;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Users.Schemas;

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
            "How long sign-in sessions last, how strong a password must be and when failed sign-ins lock an account.",
            (nameof(SessionPolicySettings.IdleMinutes), WholeNumber("The minutes without a request after which a person signs in again; 0 (the default) for no limit.").Minimum(0).Maximum(SessionPolicySettings.MaxIdleMinutes)),
            (nameof(SessionPolicySettings.AbsoluteHours), WholeNumber("The hours after signing in after which a person signs in again, however active; 0 (the default) for no limit.").Minimum(0).Maximum(SessionPolicySettings.MaxAbsoluteHours)),
            (nameof(SessionPolicySettings.PasswordMinLength), WholeNumber("The fewest characters a new password may have; 0 keeps ASP.NET Core Identity's default.").Minimum(0).Maximum(SessionPolicySettings.MaxPasswordLength)),
            (nameof(SessionPolicySettings.PasswordMinUniqueChars), WholeNumber("The fewest different characters a new password must have, at most PasswordMinLength when that is set; 0 keeps ASP.NET Core Identity's default.").Minimum(0)),
            (nameof(SessionPolicySettings.MaxFailedSignIns), WholeNumber("How many failed sign-ins in a row are allowed before the next one locks the account; 0 keeps ASP.NET Core Identity's default.").Minimum(0).Maximum(SessionPolicySettings.FailedSignInsLimit)),
            (nameof(SessionPolicySettings.LockoutMinutes), WholeNumber("How many minutes a locked account stays locked; 0 keeps ASP.NET Core Identity's default.").Minimum(0).Maximum(SessionPolicySettings.MaxLockoutMinutes)));
}
