using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.ContentTransfer.Models;
using CrestApps.OrchardCore.ContentTransfer.Services;
using CrestApps.OrchardCore.ContentTransfer.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Entities;
using OrchardCore.FileStorage;
using OrchardCore.Media;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ContentTransfer.AI;

internal sealed class StartContentExportTool : ContentTransferAIToolBase
{
    public const string TheName = "startContentExport";

    public override string Name => TheName;

    public override string Description => "Queues published items of one type. Use an enabled format extension. Dates are inclusive local calendar days. Follow the entry with getContentTransferEntry.";

    public override JsonElement JsonSchema { get; } = Schema("""
        {
          "type": "object",
          "properties": {
            "contentType": { "type": "string" },
            "format": { "type": "string" },
            "createdFrom": { "type": "string", "format": "date" },
            "createdTo": { "type": "string", "format": "date" },
            "modifiedFrom": { "type": "string", "format": "date" },
            "modifiedTo": { "type": "string", "format": "date" }
          },
          "required": ["contentType", "format"],
          "additionalProperties": false
        }
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var type = ReadString(arguments, "contentType");
        if (string.IsNullOrWhiteSpace(GetUserId(user)) || string.IsNullOrWhiteSpace(type) ||
            !await IsAuthorizedAsync(services, user, ContentTransferPermissions.ExportContentFromFile, type) ||
            await services.GetRequiredService<IContentDefinitionManager>().GetTypeDefinitionAsync(type) is not { } definition ||
            !definition.GetSettings<ContentTypeTransferSettings>().AllowBulkExport)
        {
            return NotAllowedMessage;
        }

        var format = ReadString(arguments, "format")?.TrimStart('.');
        var writer = services.GetServices<IContentTransferFileFormatProvider>().FirstOrDefault(x =>
            x.CanExport && string.Equals(x.FileExtension.TrimStart('.'), format, StringComparison.OrdinalIgnoreCase));
        if (writer == null)
        {
            return "Choose an enabled export format from listContentTransferTypes.";
        }

        var days = new Dictionary<string, DateTime?>();
        foreach (var key in new[] { "createdFrom", "createdTo", "modifiedFrom", "modifiedTo" })
        {
            if (!arguments.ContainsKey(key))
            {
                days[key] = null;
                continue;
            }

            if (!DateTime.TryParseExact(ReadString(arguments, key), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ||
                day == DateTime.MaxValue.Date || day == DateTime.MinValue)
            {
                return "Give each date as YYYY-MM-DD.";
            }

            var end = key.EndsWith("To", StringComparison.Ordinal);
            var utc = await services.GetRequiredService<ILocalClock>().ToUtcLenientAsync(end ? day.AddDays(1) : day);
            days[key] = end ? utc.AddTicks(-1) : utc;
        }

        if (days["createdFrom"] > days["createdTo"] || days["modifiedFrom"] > days["modifiedTo"] ||
            arguments.Keys.Any(key => !JsonSchema.GetProperty("properties").TryGetProperty(key, out _)))
        {
            return "Use the listed filters and give the earlier day first.";
        }

        var entry = ContentTransferQueue.NewExport(user, definition.Name, writer.FileExtension, services.GetRequiredService<IClock>().UtcNow);
        entry.Put(new ExportFilterPart
        {
            PublishedOnly = true,
            CreatedFrom = days["createdFrom"],
            CreatedTo = days["createdTo"],
            ModifiedFrom = days["modifiedFrom"],
            ModifiedTo = days["modifiedTo"],
        });

        await ContentTransferQueue.EnqueueAsync(services.GetRequiredService<YesSql.ISession>(), entry, cancellationToken);
        return Json(new { entry.EntryId, queued = true });
    }
}

internal sealed class StartContentImportTool : ContentTransferAIToolBase
{
    public const string TheName = "startContentImport";

    public override string Name => TheName;

    public override string Description => "Queues a content import from a media library file in an enabled format. Can update existing items. Does not request publication. Check the columns with listContentTransferTypes first.";

    public override JsonElement JsonSchema { get; } = Schema("""
        {
          "type": "object",
          "properties": {
            "contentType": { "type": "string" },
            "mediaPath": { "type": "string" }
          },
          "required": ["contentType", "mediaPath"],
          "additionalProperties": false
        }
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var type = ReadString(arguments, "contentType");
        if (string.IsNullOrWhiteSpace(GetUserId(user)) || string.IsNullOrWhiteSpace(type) ||
            !await IsAuthorizedAsync(services, user, ContentTransferPermissions.ImportContentFromFile, type) ||
            await services.GetRequiredService<IContentDefinitionManager>().GetTypeDefinitionAsync(type) is not { } definition ||
            !definition.GetSettings<ContentTypeTransferSettings>().AllowBulkImport)
        {
            return NotAllowedMessage;
        }

        var store = services.GetService<IMediaFileStore>();
        var path = ReadString(arguments, "mediaPath");
        if (store == null || arguments.Keys.Any(key => !JsonSchema.GetProperty("properties").TryGetProperty(key, out _)) ||
            !IsRelativeFile(path) || !string.Equals(store.NormalizePath(path), path, StringComparison.Ordinal))
        {
            return "Choose a file relative to the root of the enabled media library.";
        }

        var authorization = services.GetRequiredService<IAuthorizationService>();
        if (!await authorization.AuthorizeAsync(user, MediaPermissions.ManageMedia) ||
            !await authorization.AuthorizeAsync(user, MediaPermissions.ManageMediaFolder, (object)path))
        {
            return NotAllowedMessage;
        }

        var file = await store.GetFileInfoAsync(path);
        var limit = services.GetRequiredService<IOptions<ContentImportOptions>>().Value.MaxUploadFileSize;
        if (file == null || file.IsDirectory || file.Length <= 0 || limit > 0 && file.Length > limit ||
            ContentImportRowTypes.ResolveImportFormat(services.GetServices<IContentTransferFileFormatProvider>(), path, definition.Name) == null)
        {
            return "Choose an existing, nonempty file within the upload limit in an enabled import format.";
        }

        var content = new ImportContent { ContentTypeId = definition.Name, ContentTypeName = definition.Name, IsContentType = true };
        content.Alter<ImportContentOptionsPart>(options => options.PublishImportedContent = false);
        await using var stream = await store.GetFileStreamAsync(path);
        var entry = await ContentTransferQueue.ImportAsync(services, user, definition, content, Path.GetFileName(path), stream, cancellationToken);
        return Json(new { entry.EntryId, queued = true });
    }

    internal static bool IsRelativeFile(string path)
        => !string.IsNullOrWhiteSpace(path) && !path.Any(char.IsControl) && path.IndexOfAny([':', '%', (char)92]) < 0 &&
            path.Split('/').All(segment => !string.IsNullOrWhiteSpace(segment) && !segment.EndsWith('.') && !segment.EndsWith(' '));
}
