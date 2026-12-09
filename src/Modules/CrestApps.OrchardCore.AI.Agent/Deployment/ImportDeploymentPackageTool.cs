using System.IO.Compression;
using System.Text.Json;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;
using OrchardCore.Deployment;
using OrchardCore.Deployment.Services;
using OrchardCore.Media;

namespace CrestApps.OrchardCore.AI.Agent.Deployment;

/// <summary>
/// Imports a deployment package (.zip) kept in the media library, as the Import Package page does: the archive is
/// extracted to a temporary folder and handed to the deployment manager, which runs its recipe. It needs the permission
/// to import, and asks for approval because a package can change anything on the site.
/// </summary>
public sealed class ImportDeploymentPackageTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "importDeploymentPackage";

    // The size the Import Package page reads; a larger archive is refused before it is extracted.
    private const long MaxPackageBytes = 100 * 1024 * 1024;

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "path": { "type": "string", "description": "The path of the .zip in the media library, from listMediaFiles." }
      },
      "required": ["path"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Imports a deployment package (.zip) from the media library and runs its recipe, as the Import Package page does. A package can change anything on the site.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object> { ["Strict"] = false };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;

        if (!await AgentToolAuthorization.IsAuthorizedAsync(services, DeploymentPermissions.Import))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        if (!arguments.TryGetFirstString("path", out var path) || string.IsNullOrWhiteSpace(path) || !path.Trim().EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            return "Nothing was imported: give the media library path of a .zip deployment package.";
        }

        var mediaFileStore = services.GetService<IMediaFileStore>();

        if (mediaFileStore is null)
        {
            return "Nothing was imported: the media library is off on this site.";
        }

        var info = await mediaFileStore.GetFileInfoAsync(path.Trim());

        if (info is null || info.IsDirectory)
        {
            return $"Nothing was imported: there is no file '{path.Trim()}' in the media library. Use listMediaFiles to find it.";
        }

        if (info.Length > MaxPackageBytes)
        {
            return $"Nothing was imported: the package is larger than {MaxPackageBytes / 1024 / 1024} MB; import it on the Import Package page.";
        }

        var tempFolder = Path.Combine(Path.GetTempPath(), "ai-deployment-" + Guid.NewGuid().ToString("N"));

        try
        {
            Directory.CreateDirectory(tempFolder);

            await using (var stream = await mediaFileStore.GetFileStreamAsync(info))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Read))
            {
                // Every entry must land inside the folder, as ZipFile.ExtractToDirectory checks.
                archive.ExtractToDirectory(tempFolder);
            }

            if (!File.Exists(Path.Combine(tempFolder, "Recipe.json")))
            {
                return "Nothing was imported: the archive has no Recipe.json, so it is not a deployment package.";
            }

            await services.GetRequiredService<IDeploymentManager>().ImportDeploymentPackageAsync(new PhysicalFileProvider(tempFolder));
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException)
        {
            return $"Nothing was imported: the file could not be read as a .zip archive ({ex.Message}).";
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            services.GetService<ILogger<ImportDeploymentPackageTool>>()?.LogError(ex, "AI tool '{ToolName}' could not import the package '{Path}'.", TheName, path);

            return $"The import failed: {ex.Message} Part of the package may have been imported; the site's log has the details.";
        }
        finally
        {
            try
            {
                if (Directory.Exists(tempFolder))
                {
                    Directory.Delete(tempFolder, recursive: true);
                }
            }
            catch (IOException)
            {
                // The temporary folder is cleaned up with the server's temp folder.
            }
        }

        return AgentToolResults.Json(new
        {
            imported = true,
            path = path.Trim(),
            note = "The package's recipe ran. Some steps (content, for example) may finish after this request; check the result on the pages it changes.",
        });
    }
}
