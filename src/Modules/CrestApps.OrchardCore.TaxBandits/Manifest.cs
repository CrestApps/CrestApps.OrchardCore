using CrestApps.OrchardCore;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.TaxBandits;
using CrestApps.OrchardCore.Taxation;
using OrchardCore.Modules.Manifest;

[assembly: Module(
    Name = "TaxBandits",
    Author = CrestAppsManifestConstants.Author,
    Website = CrestAppsManifestConstants.Website,
    Version = CrestAppsManifestConstants.Version
)]

[assembly: Feature(
    Id = TaxBanditsFeatures.TaxBandits,
    Name = "TaxBandits Payroll Filing",
    Description = "Files Forms 940, 941, 943, 944, 945 and 1099-NEC with the Internal Revenue Service and Forms W-2 with the Social Security Administration through your TaxBandits account, asks for the agency's answer and marks each filing as filed once it is accepted. Another filing provider can be added the same way.",
    Category = "Finance",
    Dependencies =
    [
        PayrollConstants.Features.Payroll,
        TaxationConstants.Feature.EFiling,
    ]
)]
