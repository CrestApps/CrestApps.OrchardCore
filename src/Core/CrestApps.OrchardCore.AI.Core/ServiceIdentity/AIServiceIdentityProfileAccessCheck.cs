using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Core.Services;

namespace CrestApps.OrchardCore.AI.Core.ServiceIdentity;

/// <summary>
/// Applies <see cref="AIServiceIdentityRoleRules"/> to "Run post-session tasks as" on the save paths that don't go through
/// the profile editor: the AI profiles API, the Profile Builder and the AI tools that write profiles. A profile created
/// from a template counts the template's role as the caller's own choice.
/// </summary>
public sealed class AIServiceIdentityProfileAccessCheck : IAIProfileCapabilityAccessCheck
{
    /// <summary>
    /// The key of the error.
    /// </summary>
    public const string ErrorKey = "postSessionRole";

    private readonly AIServiceIdentityRoles _roles;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIServiceIdentityProfileAccessCheck"/> class.
    /// </summary>
    /// <param name="roles">The roles.</param>
    public AIServiceIdentityProfileAccessCheck(AIServiceIdentityRoles roles)
    {
        _roles = roles;
    }

    /// <inheritdoc/>
    public async ValueTask CheckAsync(AIProfileCapabilityAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var saved = context.Current?.GetSettings<AIServiceIdentitySettings>()?.RoleName;
        var requested = context.Changed.GetSettings<AIServiceIdentitySettings>()?.RoleName;
        var workChanged = context.Current is not null &&
            !string.Equals(AIServiceIdentityWork.GetPostSessionWork(context.Current), AIServiceIdentityWork.GetPostSessionWork(context.Changed), StringComparison.Ordinal);

        var decision = await AIServiceIdentityRoleRules.DecideAsync(_roles, context.User, saved, requested, workChanged);

        if (!decision.Allowed)
        {
            context.Errors[ErrorKey] = [AIServiceIdentityRoleRules.GetMessage(decision.Refusal, saved)];
        }
    }
}
