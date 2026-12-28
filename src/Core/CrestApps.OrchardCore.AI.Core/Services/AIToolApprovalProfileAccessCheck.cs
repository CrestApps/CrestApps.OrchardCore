using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using Microsoft.AspNetCore.Authorization;

namespace CrestApps.OrchardCore.AI.Core.Services;

/// <summary>
/// Lets only someone who may pick every AI tool make a profile run a kind of tool without asking
/// (<see cref="AIToolApprovalSettings"/>): the approval stands between the model and a tool that deletes data, changes
/// security settings or reaches outside the site, for everyone who chats with the profile. Making a kind ask again needs
/// nothing more than the permission to change the profile.
/// </summary>
public sealed class AIToolApprovalProfileAccessCheck : IAIProfileCapabilityAccessCheck
{
    /// <summary>
    /// The key of the error.
    /// </summary>
    public const string ErrorKey = "toolApproval";

    private readonly IAuthorizationService _authorizationService;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIToolApprovalProfileAccessCheck"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    public AIToolApprovalProfileAccessCheck(IAuthorizationService authorizationService)
    {
        _authorizationService = authorizationService;
    }

    /// <inheritdoc/>
    public async ValueTask CheckAsync(AIProfileCapabilityAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var added = GetKindsRunWithoutAsking(context.Changed).Except(GetKindsRunWithoutAsking(context.Current)).ToList();

        if (added.Count == 0 ||
            (context.User is not null && await _authorizationService.AuthorizeAsync(context.User, AIPermissions.AccessAnyAITool)))
        {
            return;
        }

        context.Errors[ErrorKey] = [$"You may not let these kinds of tools run without asking: {string.Join(", ", added)}. Only someone who may use any AI tool can."];
    }

    /// <summary>
    /// Gets the kinds of tools a profile runs without asking, read as the tool pipeline reads them.
    /// </summary>
    /// <param name="profile">The profile, or <see langword="null"/>.</param>
    /// <returns>The kinds that otherwise ask before every call, in a fixed order.</returns>
    public static IReadOnlyList<AIToolKind> GetKindsRunWithoutAsking(AIProfile profile)
        => profile is null
            ? []
            : [.. (ToolApprovalPolicy.FromSettings(profile.GetSettings<AIToolApprovalSettings>())?.KindsRunWithoutAsking ?? [])
                // A tool that writes asks too when it publishes (AIToolApprovalOptions).
                .Where(kind => kind.RequiresApproval() || kind == AIToolKind.Write)
                .Order()];
}
