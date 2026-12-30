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

/// <summary>A contractor's Form 1099-NEC of a filing, with the payer and the tax id when the reader may see it.</summary>
public sealed record ContractorRecordRow(PayrollFiling Filing, PayrollFilingPerson Person, Employer Employer, EmployeePayProfile Profile, string ProtectedTaxId);

/// <summary>
/// 1099-NEC contractor records: one row per contractor of each employer's current Forms 1099-NEC (the draft or the filed
/// ones, not an amended one), with the payer's details. The full tax id is read only for a user who may see full tax ids
/// of the employer, each one read is recorded, and it is encrypted for the IRIS file format.
/// </summary>
public sealed class ContractorRecordsDataSet : RecordDataSet<ContractorRecordRow>, IPayrollDataSet
{
    /// <summary>The field of the contractor's tax id, encrypted: only the IRIS file format reads it.</summary>
    public const string ProtectedTaxIdField = "ProtectedTaxId";

    private readonly IPayrollFilingManager _filings;
    private readonly IEmployerManager _employers;
    private readonly IPayProfileManager _profiles;
    private readonly IPayProfileService _profileService;
    private readonly IPayrollScopeService _scope;
    private readonly PayrollReportReader _reader;
    private readonly IDataProtectionProvider _dataProtection;

    public ContractorRecordsDataSet(IPayrollFilingManager filings, IEmployerManager employers, IPayProfileManager profiles, IPayProfileService profileService, IPayrollScopeService scope, PayrollReportReader reader, IDataProtectionProvider dataProtection, IStringLocalizer<ContractorRecordsDataSet> stringLocalizer)
        : base(new DataSetDescriptor("ContractorRecords", stringLocalizer["1099-NEC contractor records"], stringLocalizer["One row per contractor of each employer's current Form 1099-NEC filing: the payer, the contractor's name and address, their tax ID encrypted for the IRIS file format (only for those who may see full tax IDs), and the boxes. Write them as the CSV file of the IRIS Taxpayer Portal with the IRIS file format."]))
    {
        _filings = filings;
        _employers = employers;
        _profiles = profiles;
        _profileService = profileService;
        _scope = scope;
        _reader = reader;
        _dataProtection = dataProtection;

        var S = stringLocalizer;
        var payer = S["Payer"].Value;
        var contractor = S["Contractor"].Value;
        var boxes = S["Boxes"].Value;

        AddField("RecordId", S["Record ID"], DataFieldType.Text, row => $"{row.Filing.ItemId}:{row.Person.ProfileId}", contractor).Identifier();
        AddField("Year", S["Year"], DataFieldType.Integer, row => row.Filing.Year, payer);
        AddField("Status", S["Filing status"], DataFieldType.Text, row => row.Filing.Status.ToString(), payer);
        AddField("Corrects", S["Corrects a filed form"], DataFieldType.Boolean, row => !string.IsNullOrEmpty(row.Filing.AmendsId), payer);
        AddField("PayerEin", S["Payer EIN"], DataFieldType.Text, row => row.Employer?.TaxId, payer);
        AddField("PayerName", S["Payer name"], DataFieldType.Text, row => row.Employer?.LegalName ?? row.Employer?.Name, payer);
        AddField("PayerPhone", S["Payer phone"], DataFieldType.Text, row => row.Employer?.ContactPhone, payer);
        AddAddress("Payer", S["Payer address"], S["Payer address line 2"], S["Payer city"], S["Payer state"], S["Payer ZIP"], S["Payer country"], row => row.Employer?.Address, payer);
        AddField("StaffMemberId", S["Staff member ID"], DataFieldType.Text, row => row.Person.StaffMemberId, contractor);
        AddField("Name", S["Name"], DataFieldType.Text, row => row.Person.Name, contractor);
        AddField(ProtectedTaxIdField, S["Tax ID (encrypted for the IRIS file)"], DataFieldType.Text, row => row.ProtectedTaxId, contractor);
        AddAddress(string.Empty, S["Address"], S["Address line 2"], S["City"], S["State"], S["ZIP"], S["Country"], row => row.Profile?.HomeAddress, contractor);
        AddField("Box1a", S["Box {0}", "1a"], DataFieldType.Decimal, row => row.Person.Boxes.GetValueOrDefault("1"), boxes);
        AddField("Box1b", S["Box {0}", "1b"], DataFieldType.Decimal, row => row.Person.Boxes.GetValueOrDefault("1b"), boxes);
        AddField("Box1c", S["Box {0}", "1c"], DataFieldType.Text, row => row.Person.Codes?.GetValueOrDefault("1c"), boxes);
        AddField("Box1d", S["Box {0}", "1d"], DataFieldType.Decimal, row => row.Person.Boxes.GetValueOrDefault("1d"), boxes);
        AddField("Box4", S["Box {0}", "4"], DataFieldType.Decimal, row => row.Person.Boxes.GetValueOrDefault("4"), boxes);
    }

    /// <inheritdoc />
    public override async Task<bool> CanReadAsync(DataSourceContext context, CancellationToken cancellationToken = default)
        => !(await _reader.GetScopeAsync(context?.User, PayrollPermissions.ExportPayrollData, cancellationToken)).IsEmpty;

    protected override async IAsyncEnumerable<ContractorRecordRow> LoadAsync(DataSourceQuery query, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // The rows are the reader's employers' only, so a stored result of this read is that reader's alone.
        ReportRowScope.MarkRestricted(query?.Context);

        var user = query?.Context?.User;
        var scope = await _reader.GetScopeAsync(user, PayrollPermissions.ExportPayrollData, cancellationToken);

        if (scope.IsEmpty)
        {
            yield break;
        }

        foreach (var filing in await PayrollFilingRecords.CurrentAsync(_filings, scope.All ? null : [.. scope.EmployerIds], UnitedStatesTaxForms.Form1099Nec, query, cancellationToken))
        {
            var employer = await _employers.FindByIdAsync(filing.EmployerId, cancellationToken);
            var mayReveal = user is not null && await _scope.AuthorizeAsync(user, PayrollPermissions.ViewTaxIds, filing.EmployerId);

            foreach (var person in filing.People)
            {
                var profile = string.IsNullOrEmpty(person.ProfileId) ? null : await _profiles.FindByIdAsync(person.ProfileId, cancellationToken);
                var taxId = mayReveal && profile is not null ? await _profileService.RevealTaxIdAsync(profile, $"1099-NEC contractor records {filing.Year}", cancellationToken) : null;

                yield return new ContractorRecordRow(filing, person, employer, profile, FileTaxIds.Protect(_dataProtection, taxId));
            }
        }
    }

    private void AddAddress(string prefix, LocalizedString line1, LocalizedString line2, LocalizedString city, LocalizedString state, LocalizedString zip, LocalizedString country, Func<ContractorRecordRow, Addresses.Models.Address> read, string group)
    {
        AddField(prefix + "Address", line1, DataFieldType.Text, row => read(row)?.AddressLine1, group);
        AddField(prefix + "Address2", line2, DataFieldType.Text, row => read(row)?.AddressLine2, group);
        AddField(prefix + "City", city, DataFieldType.Text, row => read(row)?.City, group);
        AddField(prefix + "State", state, DataFieldType.Text, row => read(row)?.Region, group);
        AddField(prefix + "Zip", zip, DataFieldType.Text, row => read(row)?.PostalCode, group);
        AddField(prefix + "Country", country, DataFieldType.Text, row => read(row)?.Country, group);
    }
}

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
            return 0;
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

        await stream.WriteAsync(new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(IrisContractorCsv.Write(year, contractors)), cancellationToken);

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
