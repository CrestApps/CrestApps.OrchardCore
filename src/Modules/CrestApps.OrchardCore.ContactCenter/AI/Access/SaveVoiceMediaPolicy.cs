using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.ContactCenter.Core;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Media;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.ContactCenter.AI.Access;

/// <summary>
/// Checks the permission to manage the voice media library and, when the audio comes from the media library, what the
/// Media Library checks on that file.
/// </summary>
internal sealed class SaveVoiceMediaPolicy : AIToolPermissionPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SaveVoiceMediaPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    public SaveVoiceMediaPolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => ContactCenterPermissions.ManageVoiceMedia;

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!await AuthorizationService.AuthorizeAsync(context.User, Permission))
        {
            return AIToolAccessDecision.Refuse();
        }

        var mediaPath = new ContactCenterToolArguments(context.Arguments).GetString("mediaPath");
        var store = context.Services.GetService<IMediaFileStore>();

        if (mediaPath is null || store is null)
        {
            return AIToolAccessDecision.Allow();
        }

        var (path, _) = await SaveVoiceMediaTool.FindMediaFileAsync(store, mediaPath);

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
