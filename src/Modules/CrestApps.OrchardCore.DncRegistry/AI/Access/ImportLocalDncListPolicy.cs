using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Media;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.DncRegistry.AI.Access;

/// <summary>
/// Checks the permission to manage the do-not-call lists and, when the numbers come from the media library, what the Media
/// Library checks on that file.
/// </summary>
internal sealed class ImportLocalDncListPolicy : AIToolPermissionPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ImportLocalDncListPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    public ImportLocalDncListPolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => DncRegistryPermissions.ManageDncRegistrySettings;

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!await AuthorizationService.AuthorizeAsync(context.User, Permission))
        {
            return AIToolAccessDecision.Refuse();
        }

        var mediaPath = new DncToolBase.Arguments(context.Arguments).GetString("mediaPath");
        var store = context.Services.GetService<IMediaFileStore>();

        if (mediaPath is null || store is null)
        {
            return AIToolAccessDecision.Allow();
        }

        var (path, _) = await ImportLocalDncListTool.FindMediaFileAsync(store, mediaPath);

        // The tool reads no file for a path that is not a media path, and says so.
        if (path is null)
        {
            return AIToolAccessDecision.Allow();
        }

        // The path is the resource. It must be passed as an object: a text would name an authorization policy.
        var mayUseFile = await AuthorizationService.AuthorizeAsync(context.User, MediaPermissions.ManageMedia) &&
            await AuthorizationService.AuthorizeAsync(context.User, MediaPermissions.ManageMediaFolder, (object)path);

        return mayUseFile
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse($"The current user may not use '{path}' of the media library.");
    }
}
