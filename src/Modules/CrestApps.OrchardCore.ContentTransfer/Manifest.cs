using CrestApps.OrchardCore;
using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Resources;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "Content Transfer",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version,
    Description = "Provides bulk content import and export with pluggable file format support.",
    Category = "Content Management"
)]

[assembly: Feature(
    Id = ContentTransferConstants.Feature.ModuleId,
    Name = "Content Transfer",
    Description = "Provides bulk content import and export with pluggable file format support.",
    Category = "Content Management",
    Dependencies =
    [
        OrchardCoreFeatureIds.Resources,
        ResourcesConstants.Feature.Area,
    ]
)]

[assembly: Feature(
    Id = ImportLedgerConstants.Feature,
    Name = "Import Ledger",
    Description = "Keeps one outcome for every record an importer brings from another system: what it became here, why it was left out, and the totals of each run. Importers that need it enable it.",
    Category = "Content Management",
    EnabledByDependencyOnly = true,
    Dependencies =
    [
        ContentTransferConstants.Feature.ModuleId,
    ]
)]
