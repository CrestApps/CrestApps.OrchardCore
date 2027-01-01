# Content Transfer

Provides bulk content import and export with pluggable file format support.

## Features

| Feature | Id | Description |
| --- | --- | --- |
| Content Transfer | `CrestApps.OrchardCore.ContentTransfer` | Provides bulk content import and export with pluggable file format support. |
| Import Ledger | `CrestApps.OrchardCore.ContentTransfer.ImportLedger` | Keeps one outcome for every record an importer brings from another system: what it became here, why it was left out, and the totals of each run. Importers that need it enable it. |

Enable a feature under **Configuration > Features**, or with the `Feature` step of a recipe.

## Dependencies

Enabling a feature of this module enables the features it depends on:

- `OrchardCore.Resources`
- [`CrestApps.OrchardCore.Resources`](../CrestApps.OrchardCore.Resources/README.md)

## Extension points

- `IContentExportBatchHandler` (CrestApps.OrchardCore.ContentTransfer.Abstractions): An optional export hook that runs once per export page, before the page's content items are mapped to rows.
- `IContentFieldImportHandler` (CrestApps.OrchardCore.ContentTransfer.Abstractions): Handles import and export operations for a specific content field type.
- `IContentImportHandler` (CrestApps.OrchardCore.ContentTransfer.Abstractions): Handles import and export operations at the content item level.
- `IContentImportHandlerResolver` (CrestApps.OrchardCore.ContentTransfer.Abstractions): Resolves import/export handlers for content parts and fields by their type name.
- `IContentImportManager` (CrestApps.OrchardCore.ContentTransfer.Abstractions): The main service that orchestrates the import and export of content items.
- and 13 more contracts in the same projects.

## Import ledger

An importer that brings records from another system writes down one outcome for each of them with `IImportLedger`, in an `ImportRun` of its own. See [Import ledger](../../CrestApps.Docs/docs/modules/content-transfer.md#import-ledger) in the technical manual.

## Import safety

- Imported HTML body text is sanitized as the HTML body editor sanitizes it, unless the type's HTML body settings turn sanitizing off.
- CSV is written through the shared guarded `CsvWriter`: a value that starts like a formula is prefixed with `'`.
- Imports are bounded by `ContentImportOptions`: `MaxColumns` (1,000, for CSV and spreadsheets), `MaxCsvRows` (no limit unless you set one) and, for spreadsheets, `MaxRows` (1,048,576), `MaxCellLength` (1,048,576 characters, which also bounds a CSV cell, so an unclosed quote fails the file instead of reading it whole), `MaxSharedStrings` (2,000,000) and `MaxSharedStringCharacters` (50,000,000 characters for all of a workbook's shared strings together). A workbook row is read a cell at a time, never whole, and a row with more than `MaxCellsPerRow` cells (16,384) fails the file. Before a workbook opens, its decompressed size is checked: the sizes its archive declares and then the bytes each part really decompresses to, against `MaxDecompressedSize` (2 GB for all parts together), and no part of 1 MB or more may grow more than `MaxCompressionRatio` (100) times, so a zip bomb fails the file before anything is read.
- Chunked uploads must arrive in order; the temporary file grows with the chunks and is never sized up front.

## Documentation

See [Content Transfer](../../CrestApps.Docs/docs/modules/content-transfer.md) in the technical manual.
