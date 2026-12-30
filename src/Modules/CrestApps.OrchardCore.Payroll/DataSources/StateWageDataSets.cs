using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates.WageFiles;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Reports.DataSources;
using CrestApps.OrchardCore.Staff;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Taxation.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Localization;
using OrchardCore.DataSources;
using OrchardCore.DataSources.Files;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll.DataSources;

/// <summary>A person of an employer's quarterly wage file of a state.</summary>
public sealed record StateWageRow(string File, int Year, int Quarter, string EmployerId, string ProfileId, StateWageEmployer Employer, StateWagePerson Person);

/// <summary>
/// State wage records: one row per person of an employer with pay in a state in a quarter, for the state's quarterly
/// wage file. The full social security number and the date of birth are read only for a user who may see them, and are
/// encrypted for the file formats: a preview or another file never shows them.
/// </summary>
public sealed class StateWageRecordsDataSet : RecordDataSet<StateWageRow>, IPayrollDataSet
{
    /// <summary>The data set's name.</summary>
    public const string DataSetName = "StateWageRecords";

    /// <summary>The parameter with the file to read for: a state, such as US-CA, or US-WA-PFML.</summary>
    public const string FileParameter = "File";

    /// <summary>The parameter with the year.</summary>
    public const string YearParameter = "Year";

    /// <summary>The parameter with the quarter, 1 to 4.</summary>
    public const string QuarterParameter = "Quarter";

    /// <summary>The parameter with the id of one employer.</summary>
    public const string EmployerParameter = "EmployerId";

    private readonly PayrollReportReader _reader;
    private readonly IEmployerManager _employers;
    private readonly IPayProfileManager _profiles;
    private readonly IPayProfileService _profileService;
    private readonly IPayCodeManager _codes;
    private readonly IPayrollScopeService _scope;
    private readonly IStaffMemberManager _staff;
    private readonly IAuthorizationService _authorization;
    private readonly IDataProtectionProvider _dataProtection;
    private readonly ILocalClock _localClock;

    /// <summary>
    /// Initializes a new instance of the <see cref="StateWageRecordsDataSet"/> class.
    /// </summary>
    /// <param name="reader">The statements' reader.</param>
    /// <param name="employers">The employers.</param>
    /// <param name="profiles">The pay profiles.</param>
    /// <param name="profileService">The service that reveals tax ids.</param>
    /// <param name="codes">The pay codes.</param>
    /// <param name="scope">The payroll scope.</param>
    /// <param name="staff">The staff members, for a date of birth.</param>
    /// <param name="authorization">The authorization service.</param>
    /// <param name="dataProtection">The data protection provider.</param>
    /// <param name="localClock">The local clock.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public StateWageRecordsDataSet(PayrollReportReader reader, IEmployerManager employers, IPayProfileManager profiles, IPayProfileService profileService, IPayCodeManager codes, IPayrollScopeService scope, IStaffMemberManager staff, IAuthorizationService authorization, IDataProtectionProvider dataProtection, ILocalClock localClock, IStringLocalizer<StateWageRecordsDataSet> stringLocalizer)
        : base(new DataSetDescriptor(DataSetName, stringLocalizer["State wage records"], stringLocalizer["One row per person of each employer with pay in a state in a quarter, for the state's quarterly unemployment wage file: write them with one of the state wage file formats. Name the state in the parameter File, such as US-CA. Without the parameters Year and Quarter, the last quarter that ended is read."]))
    {
        _reader = reader;
        _employers = employers;
        _profiles = profiles;
        _profileService = profileService;
        _codes = codes;
        _scope = scope;
        _staff = staff;
        _authorization = authorization;
        _dataProtection = dataProtection;
        _localClock = localClock;

        var S = stringLocalizer;
        var employer = S["Employer"].Value;
        var person = S["Employee"].Value;
        var amounts = S["Amounts"].Value;

        void Text(string name, string label, Func<StateWageRow, object> value, string group)
            => AddField(name, label, DataFieldType.Text, value, group);

        void Money(string name, string label, Func<StateWageRow, object> value)
            => AddField(name, label, DataFieldType.Decimal, value, amounts);

        AddField("RecordId", S["Record ID"], DataFieldType.Text, row => $"{row.File}:{row.Year}:{row.Quarter}:{row.ProfileId}", person).Identifier();
        Text("File", S["File"], row => row.File, employer);
        AddField("Year", S["Year"], DataFieldType.Integer, row => row.Year, employer);
        AddField("Quarter", S["Quarter"], DataFieldType.Integer, row => row.Quarter, employer);
        Text("EmployerId", S["Employer ID"], row => row.EmployerId, employer);
        Text("EmployerName", S["Employer name"], row => row.Employer.Name, employer);
        Text("EmployerEin", S["Employer EIN"], row => row.Employer.Ein, employer);
        Text("EmployerAccount", S["State account number"], row => row.Employer.Account, employer);
        Text("EmployerAddress", S["Employer address"], row => row.Employer.Street, employer);
        Text("EmployerCity", S["Employer city"], row => row.Employer.City, employer);
        Text("EmployerState", S["Employer state"], row => row.Employer.State, employer);
        Text("EmployerZip", S["Employer ZIP"], row => row.Employer.Zip, employer);
        Text("ContactName", S["Contact name"], row => row.Employer.ContactName, employer);
        Text("ContactPhone", S["Contact phone"], row => row.Employer.ContactPhone, employer);
        Text("ContactEmail", S["Contact email"], row => row.Employer.ContactEmail, employer);
        AddField("TaxRate", S["Unemployment tax rate"], DataFieldType.Decimal, row => row.Employer.Rate, employer);
        Text("IndustryCode", S["Industry code (NAICS)"], row => row.Employer.Naics, employer);
        Text("CountyCode", S["County code"], row => row.Employer.County, employer);
        AddField("OutsideCounty", S["Employees outside the county"], DataFieldType.Integer, row => row.Employer.OutsideCounty, employer);
        Text("StaffMemberId", S["Staff member ID"], row => row.Person.Reference, person);
        Text(WageRecordsDataSet.ProtectedSsnField, S["Social security number (encrypted for the wage file)"], row => row.Person.Ssn, person);
        Text("FirstName", S["First name"], row => row.Person.FirstName, person);
        Text("MiddleName", S["Middle name"], row => row.Person.MiddleName, person);
        Text("LastName", S["Last name"], row => row.Person.LastName, person);
        Text(BirthDateField, S["Date of birth (encrypted for the wage file)"], row => FileTaxIds.Protect(_dataProtection, row.Person.BirthDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)), person);
        AddField("Hours", S["Hours"], DataFieldType.Decimal, row => row.Person.Hours, person);
        AddField("Month1", S["Paid for the 12th of month 1"], DataFieldType.Boolean, row => row.Person.Month1, person);
        AddField("Month2", S["Paid for the 12th of month 2"], DataFieldType.Boolean, row => row.Person.Month2, person);
        AddField("Month3", S["Paid for the 12th of month 3"], DataFieldType.Boolean, row => row.Person.Month3, person);
        Text("WagePlanCode", S["Wage plan code (California)"], row => row.Person.WagePlanCode, person);
        AddField("CareExempt", S["Exempt from long-term care (Washington)"], DataFieldType.Boolean, row => row.Person.CareExempt, person);
        Money("Wages", S["Wages subject to the tax"], row => row.Person.Wages);
        Money("TaxableWages", S["Taxable wages"], row => row.Person.TaxableWages);
        Money("ExcessWages", S["Excess wages"], row => row.Person.Wages - row.Person.TaxableWages);
        Money("IncomeTaxWages", S["State income tax wages"], row => row.Person.IncomeTaxWages);
        Money("IncomeTaxWithheld", S["State income tax withheld"], row => row.Person.IncomeTaxWithheld);
        Money("NewYorkCityTax", S["New York City tax withheld"], row => row.Person.CityTaxes.GetValueOrDefault("US-NY-NYC"));
        Money("YonkersTax", S["Yonkers tax withheld"], row => row.Person.CityTaxes.GetValueOrDefault("US-NY-YON"));
        Money("FederalWages", S["Federal income tax wages"], row => row.Person.FederalWages);
        Text("OtherStates", S["Other states of the quarter"], row => string.Join(' ', row.Person.OtherStates), person);
        Money("OtherWages", S["Wages in other states of the quarter"], row => row.Person.OtherWages);
        Text("OtherStatesOfYear", S["Other states of the year"], row => string.Join(' ', row.Person.OtherStatesOfYear), person);
        Money("OtherWagesOfYear", S["Wages in other states of the year"], row => row.Person.OtherWagesOfYear);
        Money("OtherTaxableWagesOfYear", S["Taxable wages in other states of the year"], row => row.Person.OtherTaxableWagesOfYear);
    }

    /// <summary>The field of the date of birth, encrypted: only a wage file format reads it.</summary>
    public const string BirthDateField = "ProtectedBirthDate";

    /// <inheritdoc />
    public override async Task<bool> CanReadAsync(DataSourceContext context, CancellationToken cancellationToken = default)
        => !(await _reader.GetScopeAsync(context?.User, PayrollPermissions.ExportPayrollData, cancellationToken)).IsEmpty;

    protected override async IAsyncEnumerable<StateWageRow> LoadAsync(DataSourceQuery query, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // The rows are the reader's employers' only, so a stored result of this read is that reader's alone.
        ReportRowScope.MarkRestricted(query?.Context);

        var user = query?.Context?.User;
        var scope = await _reader.GetScopeAsync(user, PayrollPermissions.ExportPayrollData, cancellationToken);

        if (scope.IsEmpty)
        {
            yield break;
        }

        string Parameter(string name)
            => query?.Parameters is { } parameters && parameters.TryGetValue(name, out var value) ? Convert.ToString(value, CultureInfo.InvariantCulture)?.Trim() : null;

        // The last quarter that ended, in the site's time zone, unless one is asked for.
        var last = DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime).AddMonths(-3);
        var year = int.TryParse(Parameter(YearParameter), NumberStyles.None, CultureInfo.InvariantCulture, out var asked) && asked is > 1999 and < 3000 ? asked : last.Year;
        var quarter = int.TryParse(Parameter(QuarterParameter), NumberStyles.None, CultureInfo.InvariantCulture, out var wanted) && wanted is >= 1 and <= 4 ? wanted : ((last.Month - 1) / 3) + 1;
        var file = Parameter(FileParameter);
        var layouts = string.IsNullOrEmpty(file)
            ? StateWageFileLayout.All.Where(layout => layout.Id == layout.State).ToList()
            : StateWageFileLayout.All.Where(layout => string.Equals(layout.Id, file, StringComparison.OrdinalIgnoreCase)).ToList();

        if (layouts.Count == 0)
        {
            throw new InvalidOperationException($"There is no wage file for {file}: choose one of {string.Join(", ", StateWageFileLayout.All.Select(layout => layout.Id))}.");
        }

        var end = new DateOnly(year, quarter * 3, DateTime.DaysInMonth(year, quarter * 3));
        var employerId = Parameter(EmployerParameter);
        var statements = (await _reader.ListStatementsByTaxDayAsync(scope, new DateOnly(year, 1, 1), end.AddDays(StateWageSums.DaysAfter), cancellationToken))
            .Where(statement => string.IsNullOrEmpty(employerId) || statement.EmployerId == employerId)
            .ToList();
        var codes = (await _codes.GetAllAsync(cancellationToken)).ToDictionary(code => code.ItemId, StringComparer.Ordinal);

        foreach (var ofEmployer in statements.GroupBy(statement => statement.EmployerId, StringComparer.Ordinal).OrderBy(group => group.Key, StringComparer.Ordinal))
        {
            if (await _employers.FindByIdAsync(ofEmployer.Key, cancellationToken) is not { } employer)
            {
                continue;
            }

            var mayReveal = user is not null && await _scope.AuthorizeAsync(user, PayrollPermissions.ViewTaxIds, employer.ItemId);
            var people = ofEmployer.GroupBy(statement => statement.ProfileId ?? statement.StaffMemberId ?? string.Empty, StringComparer.Ordinal).ToList();

            foreach (var layout in layouts)
            {
                var details = Details(employer, layout, end);

                foreach (var group in people)
                {
                    var profile = string.IsNullOrEmpty(group.Key) ? null : await _profiles.FindByIdAsync(group.Key, cancellationToken);

                    if (StateWageSums.Of(layout, group, codes, employer, profile, year, quarter) is not { } person)
                    {
                        continue;
                    }

                    var (first, middle, surname) = PersonNames.Split(string.IsNullOrWhiteSpace(profile?.LegalName) ? group.OrderBy(statement => statement.PayDate).Last().Snapshot?.EmployeeName : profile.LegalName);

                    person.Reference = group.First().StaffMemberId;
                    person.FirstName = first;
                    person.MiddleName = middle;
                    person.LastName = surname;
                    person.Ssn = FileTaxIds.Protect(_dataProtection, mayReveal && profile is not null ? await _profileService.RevealTaxIdAsync(profile, $"State wage records {layout.Id} {year} Q{quarter}", cancellationToken) : null);

                    if (layout.Requires.Contains("birthDate") && user is not null && await _staff.FindByIdAsync(person.Reference, cancellationToken) is { } member && await _authorization.AuthorizeAsync(user, StaffPermissions.ViewSensitiveStaffData, member))
                    {
                        person.BirthDate = member.DateOfBirth;
                    }

                    yield return new StateWageRow(layout.Id, year, quarter, employer.ItemId, group.Key, details, person);
                }
            }
        }
    }

    private static StateWageEmployer Details(Employer employer, StateWageFileLayout layout, DateOnly day)
    {
        var registrations = employer.Registrations.Where(registration => string.Equals(registration.Jurisdiction, layout.State, StringComparison.OrdinalIgnoreCase)).ToList();
        var registration = registrations.FirstOrDefault(candidate => (candidate.Categories ?? []).Contains(IncomeTaxCategories.Unemployment, StringComparer.OrdinalIgnoreCase))
            ?? registrations.FirstOrDefault(candidate => candidate.Categories is not { Count: > 0 });
        var settings = employer.GetUnitedStatesSettings();

        return new StateWageEmployer
        {
            Name = employer.LegalName ?? employer.Name,
            Ein = employer.TaxId,
            Account = registration?.AccountId,
            Street = employer.Address?.AddressLine1,
            City = employer.Address?.City,
            State = employer.Address?.Region,
            Zip = employer.Address?.PostalCode,
            ContactName = employer.ContactName,
            ContactPhone = employer.ContactPhone,
            ContactEmail = employer.ContactEmail,
            Rate = employer.TaxValues.FirstOrDefault(value => string.Equals(value.TaxCode, layout.State + "-SUI", StringComparison.OrdinalIgnoreCase))?.RateOn(day),
            Naics = settings.IndustryCode,
            County = settings.TexasCountyCode,
            OutsideCounty = settings.TexasEmployeesOutsideCounty ?? 0,
        };
    }
}

/// <summary>
/// Writes the rows of the state wage records data set as the state's own quarterly wage file. A file holds one state and
/// one quarter; what is missing is refused with every problem named.
/// </summary>
public abstract class StateWageFileFormat
{
    private readonly IDataProtectionProvider _dataProtection;
    private readonly ILocalClock _localClock;
    private readonly bool _csv;

    private protected StateWageFileFormat(IDataProtectionProvider dataProtection, ILocalClock localClock, bool csv)
    {
        _dataProtection = dataProtection;
        _localClock = localClock;
        _csv = csv;
    }

    /// <summary>
    /// Writes a file.
    /// </summary>
    /// <param name="stream">The stream to write to.</param>
    /// <param name="fields">The fields.</param>
    /// <param name="batches">The rows.</param>
    /// <param name="options">The options, which the agency's layout leaves no room for.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The number of people written.</returns>
    public async Task<long> WriteAsync(Stream stream, IReadOnlyList<DataField> fields, IAsyncEnumerable<DataBatch> batches, DataFileOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(batches);

        var rows = new List<Row>();

        await foreach (var batch in batches.WithCancellation(cancellationToken))
        {
            foreach (var row in batch.Rows)
            {
                var values = new Dictionary<string, object>(StringComparer.Ordinal);

                for (var i = 0; i < batch.Fields.Count && i < row.Length; i++)
                {
                    values[batch.Fields[i].Name] = row[i];
                }

                rows.Add(new Row(values));
            }
        }

        if (rows.Count == 0)
        {
            return 0;
        }

        var files = rows.Select(row => (File: row.Text("File"), Year: (int)(row.Number("Year") ?? 0), Quarter: (int)(row.Number("Quarter") ?? 0))).Distinct().ToList();

        if (files.Count > 1)
        {
            throw new InvalidOperationException($"A wage file holds one state and one quarter, and the rows have {string.Join(", ", files.Select(file => $"{file.File} {file.Year} Q{file.Quarter}"))}: set the parameters {StateWageRecordsDataSet.FileParameter}, {StateWageRecordsDataSet.YearParameter} and {StateWageRecordsDataSet.QuarterParameter} of the data set.");
        }

        var (name, year, quarter) = files[0];
        var layout = StateWageFileLayout.Find(name) ?? throw new InvalidOperationException($"There is no wage file for {name}.");

        if ((layout.Kind == StateWageFileLayout.Csv) != _csv)
        {
            throw new InvalidOperationException($"The wage file of {name} is {(_csv ? "a fixed-width text file: use the format 'State wage file (text)'" : "a CSV file: use the format 'State wage file (CSV)'")}.");
        }

        var created = DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);
        var employers = rows.GroupBy(row => row.Text("EmployerId") ?? string.Empty, StringComparer.Ordinal).Select(group => ToEmployer(group.First(), [.. group.Select(ToPerson)])).ToList();
        var (text, people) = StateWageFileWriter.Write(layout, new StateWageReport(year, quarter, created, employers));

        await stream.WriteAsync(Encoding.ASCII.GetBytes(text), cancellationToken);

        return people;
    }

    /// <summary>
    /// Refuses to read: an agency's file is written, never read.
    /// </summary>
    /// <param name="stream">The stream.</param>
    /// <param name="options">The options.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>Nothing.</returns>
    public IAsyncEnumerable<DataBatch> ReadAsync(Stream stream, DataFileOptions options, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("A state wage file is written, never read.");

    private static StateWageEmployer ToEmployer(Row row, IReadOnlyList<StateWagePerson> people)
        => new()
        {
            Name = row.Text("EmployerName"),
            Ein = row.Text("EmployerEin"),
            Account = row.Text("EmployerAccount"),
            Street = row.Text("EmployerAddress"),
            City = row.Text("EmployerCity"),
            State = row.Text("EmployerState"),
            Zip = row.Text("EmployerZip"),
            ContactName = row.Text("ContactName"),
            ContactPhone = row.Text("ContactPhone"),
            ContactEmail = row.Text("ContactEmail"),
            Rate = row.Number("TaxRate"),
            Naics = row.Text("IndustryCode"),
            County = row.Text("CountyCode"),
            OutsideCounty = (int)(row.Number("OutsideCounty") ?? 0),
            People = people,
        };

    private StateWagePerson ToPerson(Row row)
        => new()
        {
            Reference = row.Text("StaffMemberId"),
            Ssn = FileTaxIds.Unprotect(_dataProtection, row.Text(WageRecordsDataSet.ProtectedSsnField)),
            FirstName = row.Text("FirstName"),
            MiddleName = row.Text("MiddleName"),
            LastName = row.Text("LastName"),
            BirthDate = DateOnly.TryParseExact(FileTaxIds.Unprotect(_dataProtection, row.Text(StateWageRecordsDataSet.BirthDateField)), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var birth) ? birth : null,
            Hours = row.Number("Hours"),
            Month1 = row.Flag("Month1"),
            Month2 = row.Flag("Month2"),
            Month3 = row.Flag("Month3"),
            WagePlanCode = row.Text("WagePlanCode") is { Length: > 0 } plan ? plan : null,
            CareExempt = row.Flag("CareExempt"),
            Wages = row.Number("Wages") ?? 0,
            TaxableWages = row.Number("TaxableWages") ?? 0,
            IncomeTaxWages = row.Number("IncomeTaxWages") ?? 0,
            IncomeTaxWithheld = row.Number("IncomeTaxWithheld") ?? 0,
            CityTaxes = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase) { ["US-NY-NYC"] = row.Number("NewYorkCityTax") ?? 0, ["US-NY-YON"] = row.Number("YonkersTax") ?? 0 },
            FederalWages = row.Number("FederalWages") ?? 0,
            OtherStates = row.List("OtherStates"),
            OtherWages = row.Number("OtherWages") ?? 0,
            OtherStatesOfYear = row.List("OtherStatesOfYear"),
            OtherWagesOfYear = row.Number("OtherWagesOfYear") ?? 0,
            OtherTaxableWagesOfYear = row.Number("OtherTaxableWagesOfYear") ?? 0,
        };

    private sealed class Row(Dictionary<string, object> values)
    {
        public string Text(string name)
            => values.TryGetValue(name, out var value) ? Convert.ToString(value, CultureInfo.InvariantCulture) : null;

        public decimal? Number(string name)
            => values.TryGetValue(name, out var value) && value is not null and not "" ? Convert.ToDecimal(value, CultureInfo.InvariantCulture) : null;

        public bool Flag(string name)
            => values.TryGetValue(name, out var value) && value is not null and not "" && Convert.ToBoolean(value, CultureInfo.InvariantCulture);

        public string[] List(string name)
            => (Text(name) ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }
}

/// <summary>
/// The quarterly wage file of a state that takes fixed-width text: California, Florida, Michigan and Texas.
/// </summary>
public sealed class StateWageTextFileFormat : StateWageFileFormat, IDataFileFormat
{
    private static readonly LocalizationSource _displayName = LocalizationSource.Create<StateWageTextFileFormat>("State wage file (text): California, Florida, Michigan and Texas");

    /// <summary>
    /// Initializes a new instance of the <see cref="StateWageTextFileFormat"/> class.
    /// </summary>
    /// <param name="dataProtection">The data protection provider.</param>
    /// <param name="localClock">The local clock.</param>
    public StateWageTextFileFormat(IDataProtectionProvider dataProtection, ILocalClock localClock)
        : base(dataProtection, localClock, csv: false)
    {
    }

    /// <inheritdoc />
    public static string Name => "us-state-wages";

    /// <inheritdoc />
    public static LocalizationSource DisplayName => _displayName;

    /// <inheritdoc />
    public static string Extension => ".txt";

    /// <inheritdoc />
    public static string ContentType => "text/plain";
}

/// <summary>
/// The quarterly wage file of a state that takes comma-separated lines: New York and Washington, whose paid leave and
/// long-term care report is a file of its own.
/// </summary>
public sealed class StateWageCsvFileFormat : StateWageFileFormat, IDataFileFormat
{
    private static readonly LocalizationSource _displayName = LocalizationSource.Create<StateWageCsvFileFormat>("State wage file (CSV): New York and Washington");

    /// <summary>
    /// Initializes a new instance of the <see cref="StateWageCsvFileFormat"/> class.
    /// </summary>
    /// <param name="dataProtection">The data protection provider.</param>
    /// <param name="localClock">The local clock.</param>
    public StateWageCsvFileFormat(IDataProtectionProvider dataProtection, ILocalClock localClock)
        : base(dataProtection, localClock, csv: true)
    {
    }

    /// <inheritdoc />
    public static string Name => "us-state-wages-csv";

    /// <inheritdoc />
    public static LocalizationSource DisplayName => _displayName;

    /// <inheritdoc />
    public static string Extension => ".csv";

    /// <inheritdoc />
    public static string ContentType => "text/csv";
}
