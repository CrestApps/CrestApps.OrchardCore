using CrestApps.OrchardCore.ContentTransfer.Models;
using CrestApps.OrchardCore.ContentTransfer.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.FileStorage;

namespace CrestApps.OrchardCore.ContentTransfer.Controllers;

// The file with the failed rows of an import, read again from the file it imported.
public sealed partial class AdminController
{
    private async Task<FileStreamResult> ReadFailedRowsAsync(
        ContentTransferEntry entry,
        ImportFileProcessStatsPart statsPart,
        IFileStoreEntry fileInfo,
        IContentTransferFileFormatProvider formatProvider,
        IContentTransferFileFormatProvider errorsFormat)
    {
        await using var sourceStream = await _contentTransferFileStore.OpenSeekableReadStreamAsync(fileInfo, HttpContext.RequestAborted);
        var outputStream = new MemoryStream();
        statsPart.ErrorMessages ??= [];

        var categoryByRow = new Dictionary<int, string>();

        if (statsPart.ErrorCategories != null)
        {
            foreach (var (category, rows) in statsPart.ErrorCategories)
            {
                foreach (var row in rows)
                {
                    categoryByRow[row] = category;
                }
            }
        }

        // Read as the import read it, so a reshaped file's failed rows are the rows that failed. Only content types are
        // reshaped.
        var isRecordImport = await FindRecordImporterAsync(entry.ContentType) is not null;
        var contentTypeDefinition = isRecordImport ? null : await _contentDefinitionManager.GetTypeDefinitionAsync(entry.ContentType);

        using (var reader = await ContentTransferFileReaders.TransformAsync(
            isRecordImport ? [] : HttpContext.RequestServices.GetServices<IContentTransferFileReaderTransformer>(),
            () =>
            {
                sourceStream.Position = 0;

                return formatProvider.CreateReader(sourceStream);
            },
            contentTypeDefinition,
            HttpContext.RequestAborted))
        using (var writer = errorsFormat.CreateWriter(outputStream, entry.ContentType))
        {
            var columnNames = reader.GetColumnNames().ToList();
            columnNames.Add(S["Errors"]);
            writer.WriteHeader(columnNames);

            var rowIndex = 1;

            foreach (var rowValues in reader.ReadRows())
            {
                if (!statsPart.Errors.Contains(rowIndex))
                {
                    rowIndex++;
                    continue;
                }

                if (!statsPart.ErrorMessages.TryGetValue(rowIndex, out var errorMessage))
                {
                    // Past the stored messages, the row's reason is the kind of error it was recorded with.
                    errorMessage = categoryByRow.TryGetValue(rowIndex, out var category)
                        ? category
                        : S["The row failed to import. Error details are kept for the first {0} failed rows only.", ImportFileProcessStatsPart.MaxStoredErrorMessages];
                }

                var values = rowValues.ToList();
                values.Add(errorMessage);
                writer.WriteRow(values);
                rowIndex++;
            }

            writer.Flush();
        }

        outputStream.Position = 0;

        return new FileStreamResult(outputStream, errorsFormat.ContentType)
        {
            FileDownloadName = $"{entry.ContentType}_Errors{errorsFormat.FileExtension}",
        };
    }
}
