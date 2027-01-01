using System.Runtime.CompilerServices;
using System.Text;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Reports.DataSources;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using OrchardCore.DataSources.Files;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Payroll.DataSources;

/// <summary>
/// The CSV file of Forms 1099-NEC for the Internal Revenue Service's IRIS Taxpayer Portal, for the 1099-NEC contractor
/// records data set. A file holds one tax year, the latest among the rows.
/// </summary>
public sealed class IrisContractorDataFileFormat : IDataFileFormat
{
    private static readonly LocalizationSource _displayName = LocalizationSource.Create<IrisContractorDataFileFormat>("IRIS Taxpayer Portal CSV (1099-NEC contractor records)");

    private readonly IDataProtectionProvider _dataProtection;

    /// <summary>
    /// Initializes a new instance of the <see cref="IrisContractorDataFileFormat"/> class.
    /// </summary>
    /// <param name="dataProtection">The data protection provider, to read the tax ids.</param>
    public IrisContractorDataFileFormat(IDataProtectionProvider dataProtection)
    {
        _dataProtection = dataProtection;
    }

    /// <inheritdoc />
    public static string Name => "iris-1099-nec";

    /// <inheritdoc />
    public static LocalizationSource DisplayName => _displayName;

    /// <inheritdoc />
    public static string Extension => ".csv";

    /// <inheritdoc />
    public static string ContentType => "text/csv";

    /// <inheritdoc />
    /// <returns>The number of forms written.</returns>
    public async Task<long> WriteAsync(Stream stream, IReadOnlyList<DataField> fields, IAsyncEnumerable<DataBatch> batches, DataFileOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(fields);
        ArgumentNullException.ThrowIfNull(batches);

        var (rows, year) = await PayrollFilingRecords.LatestYearAsync(batches, cancellationToken);

        if (rows.Count == 0)
        {
            throw PayrollFilingRecords.NoRows();
        }

        if (FileFormatServices.Get<FileTaxIdReader>() is { } taxIds)
        {
            await taxIds.ReadAsync(rows, ContractorRecordsDataSet.ProtectedTaxIdField, cancellationToken);
        }

        var contractors = rows.Select(row => new IrisContractor(
            year,
            PayrollFilingRecords.Text(row, "PayerName"),
            PayrollFilingRecords.Text(row, "PayerEin"),
            PayrollFilingRecords.Text(row, "PayerPhone"),
            Address(row, "Payer"),
            PayrollFilingRecords.Text(row, "StaffMemberId"),
            PayrollFilingRecords.Text(row, "Name"),
            FileTaxIds.Unprotect(_dataProtection, PayrollFilingRecords.Text(row, ContractorRecordsDataSet.ProtectedTaxIdField)),
            Address(row, string.Empty),
            PayrollFilingRecords.Money(row, "Box1a"),
            PayrollFilingRecords.Money(row, "Box4"),
            bool.TryParse(PayrollFilingRecords.Text(row, "Corrects"), out var corrects) && corrects)).ToList();

        var layouts = FileFormatServices.Get<IPayrollFileLayoutManager>() ?? throw new InvalidOperationException("The IRIS file is written in the scope of a site, which has its layout.");
        var record = await layouts.FindForAsync(PayrollFileLayoutFormat.ContractorForms, "US", year, cancellationToken);
        var layout = record is null ? null : PayrollFileLayoutReader.ContractorForms(record);

        await stream.WriteAsync(new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(IrisContractorCsv.Write(layout, year, contractors)), cancellationToken);

        return contractors.Count;
    }

    /// <inheritdoc />
    public IAsyncEnumerable<DataBatch> ReadAsync(Stream stream, DataFileOptions options, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("The IRIS format is written, never read.");

    private static IrisAddress Address(Dictionary<string, object> row, string prefix)
        => new(
            PayrollFilingRecords.Text(row, prefix + "Address"),
            PayrollFilingRecords.Text(row, prefix + "Address2"),
            PayrollFilingRecords.Text(row, prefix + "City"),
            PayrollFilingRecords.Text(row, prefix + "State"),
            PayrollFilingRecords.Text(row, prefix + "Zip"),
            PayrollFilingRecords.Text(row, prefix + "Country"));
}
