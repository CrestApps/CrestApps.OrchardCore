using System.Runtime.CompilerServices;
using System.Text;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Reports.DataSources;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.DataSources;
using OrchardCore.DataSources.Files;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll.DataSources;

/// <summary>A liability period with its employer's name.</summary>
public sealed record TaxLiabilityRow(TaxLiabilityPeriod Period, string EmployerName);

/// <summary>
/// Tax liabilities: one row per employer, jurisdiction, group and deposit period, for those who may export payroll
/// data, filtered by the period's last day.
/// </summary>
public sealed class TaxLiabilitiesDataSet : RecordDataSet<TaxLiabilityRow>, IPayrollDataSet
{
    private readonly ITaxLiabilityService _liabilities;
    private readonly IEmployerManager _employers;
    private readonly PayrollReportReader _reader;
    private readonly ILocalClock _localClock;

    public TaxLiabilitiesDataSet(ITaxLiabilityService liabilities, IEmployerManager employers, PayrollReportReader reader, ILocalClock localClock, IStringLocalizer<TaxLiabilitiesDataSet> stringLocalizer)
        : base(new DataSetDescriptor("TaxLiabilities", stringLocalizer["Tax liabilities"], stringLocalizer["One row per employer, jurisdiction, group of taxes and deposit period: what the employees' and the employer's taxes owe, what was deposited, what is left and when it is due."]))
    {
        _liabilities = liabilities;
        _employers = employers;
        _reader = reader;
        _localClock = localClock;

        var S = stringLocalizer;
        var group = S["Liability"].Value;

        AddField("Key", S["Key"], DataFieldType.Text, row => row.Period.Key, group).Identifier();
        AddField("EmployerId", S["Employer ID"], DataFieldType.Text, row => row.Period.EmployerId, group);
        AddField("EmployerName", S["Employer"], DataFieldType.Text, row => row.EmployerName, group);
        AddField("Jurisdiction", S["Jurisdiction"], DataFieldType.Text, row => row.Period.Jurisdiction, group);
        AddField("Group", S["Taxes"], DataFieldType.Text, row => row.Period.Group, group);
        AddField("Agency", S["Paid to"], DataFieldType.Text, row => row.Period.AgencyName, group);
        AddField("Schedule", S["Deposit schedule"], DataFieldType.Text, row => row.Period.Schedule, group);
        AddField("PeriodStart", S["Period start"], DataFieldType.Date, row => row.Period.PeriodStart.ToDateTime(TimeOnly.MinValue), group);
        AddField("PeriodEnd", S["Period end"], DataFieldType.Date, row => row.Period.PeriodEnd.ToDateTime(TimeOnly.MinValue), group);
        AddField("DueDate", S["Due"], DataFieldType.Date, row => row.Period.DueDate.ToDateTime(TimeOnly.MinValue), group);
        AddField("Currency", S["Currency"], DataFieldType.Text, row => row.Period.Currency, group);
        AddField("EmployeeTaxes", S["Employees' taxes"], DataFieldType.Decimal, row => row.Period.EmployeeTaxes, group);
        AddField("EmployerTaxes", S["Employer's taxes"], DataFieldType.Decimal, row => row.Period.EmployerTaxes, group);
        AddField("Owed", S["Owed"], DataFieldType.Decimal, row => row.Period.Owed, group);
        AddField("Deposited", S["Deposited"], DataFieldType.Decimal, row => row.Period.Deposited, group);
        AddField("Balance", S["Balance"], DataFieldType.Decimal, row => row.Period.Balance, group);

        Descriptor.DefaultDateField = "PeriodEnd";
    }

    /// <inheritdoc />
    public override async Task<bool> CanReadAsync(DataSourceContext context, CancellationToken cancellationToken = default)
        => !(await _reader.GetScopeAsync(context?.User, PayrollPermissions.ExportPayrollData, cancellationToken)).IsEmpty;

    protected override async IAsyncEnumerable<TaxLiabilityRow> LoadAsync(DataSourceQuery query, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // The rows are the reader's employers' only, so a stored result of this read is that reader's alone.
        ReportRowScope.MarkRestricted(query?.Context);

        var scope = await _reader.GetScopeAsync(query?.Context?.User, PayrollPermissions.ExportPayrollData, cancellationToken);

        if (scope.IsEmpty)
        {
            yield break;
        }

        // Without dates, this year and the last, in the site's time zone.
        var (from, to) = DataConditions.DateRange(query.Conditions ?? [], "PeriodEnd");
        var year = (await _localClock.GetLocalNowAsync()).Year;
        var first = from.HasValue ? DateOnly.FromDateTime(from.Value) : new DateOnly(year - 1, 1, 1);
        var last = to.HasValue ? DateOnly.FromDateTime(to.Value) : new DateOnly(year, 12, 31);

        foreach (var employer in await _employers.GetAllAsync(cancellationToken))
        {
            if (!scope.All && !scope.EmployerIds.Contains(employer.ItemId))
            {
                continue;
            }

            foreach (var period in await _liabilities.ListAsync(employer.ItemId, first, last, cancellationToken))
            {
                yield return new TaxLiabilityRow(period, employer.Name);
            }
        }
    }
}

/// <summary>A person's wage statement of a filing, with its employer and the tax id when the reader may see it.</summary>
public sealed record WageRecordRow(PayrollFiling Filing, PayrollFilingPerson Person, Employer Employer, EmployeePayProfile Profile, string Ssn, string SubmitterUserId, string EmploymentCode = "R", string SignaturePin = null);

/// <summary>
/// W-2 wage records: one row per person of each employer's current wage statements (the draft or the filed ones, not
/// an amended one), with the employer's and the submitter's details the SSA file needs. The full social security
/// number is read only for a user who may see full tax ids of the employer, each one read is recorded, and it is
/// encrypted for the EFW2 file format: a preview or another file never shows it.
/// </summary>
public sealed class WageRecordsDataSet : WageRecordsDataSetBase<WageRecordRow>
{
    /// <summary>The agency a registration names to carry the SSA submitter's user id as its account id.</summary>
    public const string SsaAgency = "SSA";

    /// <summary>The field of the social security number, encrypted: only the EFW2 file format reads it.</summary>
    public const string ProtectedSsnField = "ProtectedSsn";

    /// <summary>The field of the employer signature PIN, encrypted: only the EFW2 file format reads it.</summary>
    public const string ProtectedSignaturePinField = "ProtectedSignaturePin";

    private readonly IServiceProvider _serviceProvider;
    private readonly IDataProtectionProvider _dataProtection;
    private readonly ILogger _logger;

    public WageRecordsDataSet(IServiceProvider serviceProvider, IPayrollFilingManager filings, IEmployerManager employers, IPayProfileManager profiles, IPayrollScopeService scope, PayrollReportReader reader, IDataProtectionProvider dataProtection, ILogger<WageRecordsDataSet> logger, IStringLocalizer<WageRecordsDataSet> stringLocalizer)
        : base(new DataSetDescriptor("WageRecords", stringLocalizer["W-2 wage records"], stringLocalizer["One row per person of each employer's current Form W-2 filing: the employer and submitter, the person's name and address, their social security number encrypted for the EFW2 file format (only for those who may see full tax IDs), and the boxes. Write them as an SSA EFW2 file with the EFW2 file format."]),
            row => $"{row.Filing.ItemId}:{row.Person.ProfileId}",
            row => row,
            filings,
            employers,
            profiles,
            scope,
            reader,
            dataProtection,
            stringLocalizer)
    {
        _serviceProvider = serviceProvider;
        _dataProtection = dataProtection;
        _logger = logger;

        AddField(ProtectedSignaturePinField, stringLocalizer["Employer signature PIN (encrypted for the EFW2 file)"], DataFieldType.Text, row => row.SignaturePin, stringLocalizer["Employer"].Value);
    }

    /// <summary>The field with the occupation codes of a person's cash tips, such as 102, 101.</summary>
    public const string TippedOccupationsField = "Box14b";

    /// <summary>The field with the code of the return the employer files: R for Form 941, F for Form 944, A for Form 943.</summary>
    public const string EmploymentCodeField = "EmploymentCode";

    /// <summary>The field with the boxes the EFW2 file can't hold, such as 11 1200.00.</summary>
    public const string OtherBoxesField = "OtherBoxes";

    /// <summary>
    /// The parameter that reads a year's draft W-2 filing, such as an amendment being prepared, instead of the one filed.
    /// </summary>
    public const string DraftParameter = "Draft";

    protected override async IAsyncEnumerable<WageRecordRow> LoadAsync(DataSourceQuery query, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var pins = new Dictionary<string, string>(StringComparer.Ordinal);

        await foreach (var row in RecordsAsync(query, keep: null, cancellationToken))
        {
            // The PIN signs the file, so only a reader who may see the full numbers that go in it gets it.
            if (row.Ssn is null)
            {
                yield return row;

                continue;
            }

            if (!pins.TryGetValue(row.Filing.EmployerId, out var pin))
            {
                var settings = row.Employer.GetUnitedStatesSettings();
                var stored = new StoredSecret(settings.SsaSignaturePin, settings.SsaSignaturePinSecretName);
                var value = stored.IsSet ? await _serviceProvider.ReadSecretAsync(UnitedStatesEmployerSettings.SsaSignaturePinPurpose, stored, _logger) : null;

                // One that is saved and can't be read is carried on as what no PIN looks like, so the file is refused.
                pins[row.Filing.EmployerId] = pin = stored.IsSet ? FileTaxIds.Protect(_dataProtection, value ?? "?") : null;
            }

            yield return row with { SignaturePin = pin };
        }
    }
}

/// <summary>
/// The SSA's EFW2 format, for the W-2 wage records data set: a Create a file step with it writes the file of the
/// year's wage statements. Rows are read by their field names; an employer is one EIN; a file holds one tax year, the
/// latest among the rows.
/// </summary>
public sealed class Efw2DataFileFormat : IDataFileFormat
{
    private readonly IDataProtectionProvider _dataProtection;

    /// <summary>
    /// Initializes a new instance of the <see cref="Efw2DataFileFormat"/> class.
    /// </summary>
    /// <param name="dataProtection">The data protection provider, to read the social security numbers.</param>
    public Efw2DataFileFormat(IDataProtectionProvider dataProtection)
    {
        _dataProtection = dataProtection;
    }

    private static readonly LocalizationSource _displayName = LocalizationSource.Create<Efw2DataFileFormat>("SSA EFW2 (W-2 wage records)");

    /// <inheritdoc />
    public static string Name => "efw2";

    /// <inheritdoc />
    public static LocalizationSource DisplayName => _displayName;

    /// <inheritdoc />
    public static string Extension => ".txt";

    /// <inheritdoc />
    public static string ContentType => "text/plain";

    /// <inheritdoc />
    /// <returns>The number of people written.</returns>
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
            await taxIds.ReadAsync(rows, WageRecordsDataSet.ProtectedSsnField, cancellationToken);
        }

        // Every person needs their full number: a row without it is the publisher not seeing tax ids, or a profile
        // with none. The file is refused rather than written with zeros.
        var people = WageFilePeople.Read(_dataProtection, rows, "EFW2");

        WageFilePeople.CheckBoxes(rows, "EFW2");

        var employers = rows
            .GroupBy(row => PayrollFilingRecords.Text(row, "EmployerEin") ?? string.Empty, StringComparer.Ordinal)
            .Select(group => WageFilePeople.Employer(group.First(), [.. group.Select(row => people[row])]) with
            {
                SignaturePin = FileTaxIds.Unprotect(_dataProtection, PayrollFilingRecords.Text(group.First(), WageRecordsDataSet.ProtectedSignaturePinField)),
            })
            .ToList();
        var submitter = WageFilePeople.Submitter(rows[0]);

        WageFilePeople.CheckEmployers(submitter, employers);

        var bytes = Encoding.ASCII.GetBytes(UnitedStatesEfw2.Write(submitter, employers, year));

        await stream.WriteAsync(bytes, cancellationToken);

        return rows.Count;
    }

    /// <inheritdoc />
    public IAsyncEnumerable<DataBatch> ReadAsync(Stream stream, DataFileOptions options, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("The EFW2 format is written, never read.");
}
