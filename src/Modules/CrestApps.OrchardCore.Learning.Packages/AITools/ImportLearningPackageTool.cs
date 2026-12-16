using System.Security.Claims;
using CrestApps.OrchardCore.Learning.Core.AI;
using CrestApps.OrchardCore.Learning.Packages.Core.Services;
using CrestApps.OrchardCore.Learning.Packages.Models;
using CrestApps.OrchardCore.Learning.Packages.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.Media;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Learning.Packages.AITools;

/// <summary>
/// Imports a SCORM, cmi5 or IMS content package from the media library into a package course item, as the item's
/// Upload package page does with an uploaded file: <see cref="LearningPackagesPermissions.ImportLearningPackages"/> and
/// <see cref="CommonPermissions.EditContent"/> on the item, the same size limit, and a draft for an author to publish.
/// The file also needs the Media Library's permissions on its folder.
/// </summary>
internal sealed class ImportLearningPackageTool : LearningToolBase
{
    public const string TheName = "importLearningPackage";

    /// <inheritdoc />
    public override string Name => TheName;

    /// <inheritdoc />
    public override string Description => "Imports a SCORM 1.2, SCORM 2004, cmi5 or IMS content package (a .zip already in the media library) into a package course item, as its Upload package page does. The item is saved as a draft: publish it to give it to learners.";

    /// <inheritdoc />
    protected override string SchemaText => """
        {
          "type": "object",
          "properties": {
            "itemId": { "type": "string", "description": "The package course item's id." },
            "mediaPath": { "type": "string", "description": "The .zip file's path in the media library, such as 'courses/safety.zip'." }
          },
          "required": ["itemId", "mediaPath"],
          "additionalProperties": false
        }
        """;

    /// <inheritdoc />
    protected override Permission Permission => LearningPackagesPermissions.ImportLearningPackages;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var itemId = Read(arguments, "itemId");
        var item = itemId is null ? null : await services.GetRequiredService<IContentManager>().GetAsync(itemId, VersionOptions.Latest);

        if (item is null || !item.TryGet<LearningPackagePart>(out _))
        {
            return $"Nothing was imported: '{itemId}' is not a package course item.";
        }

        if (!await IsAllowedAsync(services, user, CommonPermissions.EditContent, item))
        {
            return Denied(CommonPermissions.EditContent);
        }

        var mediaPath = Read(arguments, "mediaPath")?.TrimStart('/');
        var media = services.GetService<IMediaFileStore>();
        var file = media is null || string.IsNullOrEmpty(mediaPath) ? null : await media.GetFileInfoAsync(mediaPath);

        if (file is null || file.IsDirectory)
        {
            return $"Nothing was imported: '{mediaPath}' is not a file in the media library.";
        }

        // The Media Library checks the folder permission with the path as the resource.
        if (!await IsAllowedAsync(services, user, MediaPermissions.ManageMedia) || !await IsAllowedAsync(services, user, MediaPermissions.ManageMediaFolder, mediaPath))
        {
            return $"Nothing was imported: the user isn't allowed to use the media file '{mediaPath}'.";
        }

        if (!string.Equals(Path.GetExtension(file.Name), ".zip", StringComparison.OrdinalIgnoreCase))
        {
            return "Nothing was imported: a package is a .zip file.";
        }

        var maxBytes = services.GetRequiredService<IOptions<LearningPackageOptions>>().Value.MaxUploadBytes;

        if (file.Length > maxBytes)
        {
            return $"Nothing was imported: the file is larger than the package limit of {maxBytes / (1024 * 1024)} MB.";
        }

        PackageItemImportOutcome outcome;

        await using (var content = await media.GetFileStreamAsync(file))
        {
            outcome = await services.GetRequiredService<LearningPackageItemImport>().ImportAsync(item, file.Name, content, UserIdOf(user), cancellationToken);
        }

        if (!outcome.Succeeded)
        {
            return "Nothing was imported: " + outcome.Error;
        }

        var result = outcome.Result;
        var warning = result.UsesScormDriver && await services.GetRequiredService<PackageContentHostProvider>().GetOriginAsync() is null
            ? "This package uses Articulate's SCORM Driver (Rise or Storyline 360), which runs in several frames. It shows a blank page until a package content host is set under Settings > Learning Packages."
            : null;

        return Json(new
        {
            message = "The package was imported into the item's draft. Publish the item to give it to learners.",
            item = item.DisplayText,
            title = result.Cmi5?.Title ?? result.Manifest?.Title,
            standard = result.Cmi5 is not null ? "cmi5" : result.Manifest?.Standard,
            parts = result.Cmi5 is not null ? result.Cmi5.Aus.Count : result.Manifest?.Scos.Count ?? 0,
            files = result.FileCount,
            warning,
        });
    }
}
