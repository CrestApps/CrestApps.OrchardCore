using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.FileStorage;
using OrchardCore.Media;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// Imports a QTI 2.1 or 3.0 package or item from the media library into a question bank, as the bank's Import page does
/// with an uploaded file: the QTI import format reads it, the bank manager matches and saves the questions, and a check
/// is a dry run that saves nothing. It needs Manage question banks, and the right to use the media file, as the Media
/// Library checks it; it never reads outside the media library.
/// </summary>
public sealed class ImportQuestionBankFileTool : QuestionBankToolBase
{
    /// <summary>
    /// The name of the QTI import format.
    /// </summary>
    public const string QtiFormat = "Qti";

    // The most a form upload takes by default, as the Import page's upload is limited.
    private const long MaxBytes = 30_000_000;

    private const string PublicPrefix = "media/";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "bank": { "type": "string", "description": "The question bank's technical name or id." },
            "mediaPath": { "type": "string", "description": "The path of the QTI file (a .zip package or an .xml item) in the media library, such as imports/quiz.zip." },
            "checkOnly": { "type": "boolean", "description": "Optional. True to only check the file and say what would be added or updated, saving nothing. Default false." }
          },
          "required": ["bank", "mediaPath"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => SurveysAIConstants.Tools.ImportQuestionBankFile;

    /// <inheritdoc />
    public override string Description => "Imports the questions of a QTI 2.1 or 3.0 file (a .zip package or an .xml item) from the media library into a question bank, or only checks it. Says how many questions were added or updated, with the file's errors.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        const string Refused = "Nothing was imported";

        var (bank, error) = await AuthorizeBankAsync(services, user, Read(arguments, "bank"), SurveysPermissions.ManageQuestionBanks, Refused, cancellationToken);

        if (bank is null)
        {
            return error;
        }

        var format = services.GetServices<ISurveyImportFormat>().FirstOrDefault(item => string.Equals(item.Name, QtiFormat, StringComparison.OrdinalIgnoreCase));

        if (format is null)
        {
            return $"{Refused}: QTI import is not enabled on this site.";
        }

        var store = services.GetService<IMediaFileStore>();

        if (store is null)
        {
            return $"{Refused}: the media library is not available on this site. Import the file on the bank's Import page instead.";
        }

        var mediaPath = Read(arguments, "mediaPath");

        if (mediaPath is null || !TryNormalizePath(store, mediaPath, out var path))
        {
            return $"{Refused}: '{mediaPath}' is not a media path. Give the path from the root of the media library, such as imports/quiz.zip, without a drive or a '..' segment.";
        }

        var file = await store.GetFileInfoAsync(path);

        // A path copied from a file's public address starts with the media library's address prefix.
        if ((file is null || file.IsDirectory) && path.StartsWith(PublicPrefix, StringComparison.OrdinalIgnoreCase)
            && await store.GetFileInfoAsync(path[PublicPrefix.Length..]) is { IsDirectory: false } candidate)
        {
            path = path[PublicPrefix.Length..];
            file = candidate;
        }

        if (file is null || file.IsDirectory)
        {
            return $"{Refused}: there is no media file at '{path}'.";
        }

        // The Media Library checks the folder permission with the path as the resource.
        var authorizationService = services.GetRequiredService<IAuthorizationService>();

        if (!await authorizationService.AuthorizeAsync(user, MediaPermissions.ManageMedia) ||
            !await authorizationService.AuthorizeAsync(user, MediaPermissions.ManageMediaFolder, (object)path))
        {
            return $"{Refused}: the user isn't allowed to use the media file '{path}'.";
        }

        if (!format.Extensions.Contains(Path.GetExtension(file.Name), StringComparer.OrdinalIgnoreCase))
        {
            return $"{Refused}: '{path}' is not a QTI file; it must be a {string.Join(" or ", format.Extensions)} file.";
        }

        if (file.Length <= 0 || file.Length > MaxBytes)
        {
            return $"{Refused}: the media file '{path}' is empty or larger than 30 MB.";
        }

        var check = ReadBool(arguments, "checkOnly") == true;
        SurveyImportResult read;

        // A check is a dry run: the file is read without keeping anything, such as the images of a package.
        await using (var stream = await store.GetFileStreamAsync(path))
        {
            read = check
                ? await format.CheckAsync(file.Name, stream, cancellationToken)
                : await format.ReadAsync(file.Name, stream, cancellationToken);
        }

        var manager = services.GetRequiredService<IQuestionBankManager>();
        var summary = check
            ? await manager.CheckImportAsync(bank.ItemId, read.Questions, cancellationToken)
            : await manager.ImportAsync(bank.ItemId, read.Questions, cancellationToken);

        return Json(new
        {
            bank = bank.Name,
            file = path,
            checkedOnly = check,
            questionsRead = read.Questions.Count,
            added = summary.Created,
            updated = summary.Updated,
            errors = read.Errors.Concat(summary.Errors).ToList(),
            notices = summary.Notices.Count == 0 ? null : summary.Notices,
            note = check ? "Nothing was saved: this was a check. Call importQuestionBankFile again without checkOnly to import." : null,
        });
    }

    // A path the permission check could read as another folder than the store does is refused: a drive or scheme, a '.'
    // or '..' segment, an empty segment and URL-encoded or control characters.
    private static bool TryNormalizePath(IMediaFileStore store, string value, out string path)
    {
        path = store.NormalizePath(value.Trim().Replace('\\', '/').Trim('/')) ?? string.Empty;

        return path.Length > 0 &&
            !path.Contains(':', StringComparison.Ordinal) &&
            !path.Contains('%', StringComparison.Ordinal) &&
            !path.Any(char.IsControl) &&
            path.Split('/').All(segment => !string.IsNullOrWhiteSpace(segment) && segment is not "." and not ".." && !segment.EndsWith('.') && !segment.EndsWith(' '));
    }
}
