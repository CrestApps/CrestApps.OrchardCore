using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.AI.Agent.Media;
using CrestApps.OrchardCore.AI.Agent.Shortcodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent.Agents;

/// <summary>
/// Adds the Media Agent. It carries the media library tools while Media is on and the shortcodes tool while Shortcodes
/// is on, and is listed when any of them is.
/// </summary>
public sealed class MediaAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "media-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MediaAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public MediaAgentStartup(IStringLocalizer<MediaAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Media Agent"];
            agent.Description = S["Works with the media library: lists folders and files, reads a file's details or text, imports a file from a web link, moves, renames, copies and deletes files, lists the shortcodes that can be used in HTML or Markdown bodies, lists, creates and changes media profiles (resize presets), shows where and how media is stored, and clears the cache of a remote media store. Hand it any job about images, documents and other files in the media library, image sizes and media storage. Pass the file paths or names, the folder, and any web link the user gave."];
            agent.Instructions = """
                You work with the site's media library.
                - Find a file's exact path with listMediaFiles, or check it with getMediaFile, before you move, rename or delete it.
                - Use importMediaFromUrl when the job gives a link to an image or document. It replaces an existing file only when overwrite is set.
                - moveMediaFiles doesn't update content that uses the old path, and deleteMedia removes files for good and leaves broken media behind, so say which content needs fixing. Folders can't be deleted with deleteMedia.
                - Use listShortcodes to see which shortcodes can be used in HTML or Markdown bodies.
                - Read the media profiles with listMediaProfiles before saveMediaProfile; a profile is a resize preset a media field or a Liquid filter asks for by name.
                - getMediaStorageOptions shows the allowed file types and size; they come from configuration and are not changed here. purgeMediaCache only matters for media kept in Azure or S3.
                """;

            agent.AddTools(
                ListMediaFilesTool.TheName,
                GetMediaFileTool.TheName,
                ImportMediaFromUrlTool.TheName,
                MoveMediaFilesTool.TheName,
                DeleteMediaTool.TheName,
                ListShortcodesTool.TheName,
                ListMediaProfilesTool.TheName,
                SaveMediaProfileTool.TheName,
                GetMediaStorageOptionsTool.TheName,
                PurgeMediaCacheTool.TheName);
        });
    }
}
