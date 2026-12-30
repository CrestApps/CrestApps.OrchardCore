using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using CrestApps.OrchardCore.Payroll.Core.Canada;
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
/// One row per RL-1 slip of each employer's current RL-1 filing: the employer's identification number, the person's name
/// and address, the last digits of their social insurance number, whether the slip is original, amended, cancelled or unchanged, and
/// the boxes. Revenu Québec's XML file isn't made here: it needs a transmitter number, slip numbers and an authorization
/// Revenu Québec gives.
/// </summary>
public sealed class Rl1SlipsDataSet : RecordDataSet<T4SlipRow>, IPayrollDataSet
{
    /// <summary>The boxes, and the names of their fields.</summary>
    public static readonly IReadOnlyList<string> Boxes = ["A", "B.A", "B.B", "C", "E", "G", "H", "I"];

    private readonly IPayrollFilingManager _filings;
    private readonly IEmployerManager _employers;
    private readonly IPayProfileManager _profiles;
    private readonly PayrollReportReader _reader;

    /// <summary>
    /// Initializes a new instance of the <see cref="Rl1SlipsDataSet"/> class.
    /// </summary>
    /// <param name="filings">The filings.</param>
    /// <param name="employers">The employers.</param>
    /// <param name="profiles">The pay profiles.</param>
    /// <param name="reader">The report reader.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public Rl1SlipsDataSet(IPayrollFilingManager filings, IEmployerManager employers, IPayProfileManager profiles, PayrollReportReader reader, IStringLocalizer<Rl1SlipsDataSet> stringLocalizer)
        : base(new DataSetDescriptor("Rl1Slips", stringLocalizer["RL-1 slips"], stringLocalizer["One row per RL-1 slip of each employer's current RL-1 filing: whether it is original, amended, cancelled or unchanged, the person's name and address, the last digits of their social insurance number and the boxes."]))
    {
        _filings = filings;
        _employers = employers;
        _profiles = profiles;
        _reader = reader;

        var S = stringLocalizer;
        var employerGroup = S["Employer"].Value;
        var person = S["Employee"].Value;
        var boxes = S["Boxes"].Value;

        AddField("RecordId", S["Record ID"], DataFieldType.Text, row => $"{row.Filing.ItemId}:{row.Person.ProfileId}", person).Identifier();
        AddField("SlipType", S["Slip type"], DataFieldType.Text, row => row.SlipType, person);
        AddField("Year", S["Year"], DataFieldType.Integer, row => row.Filing.Year, employerGroup);
        AddField("IdentificationNumber", S["Revenu Québec identification number"], DataFieldType.Text, row => CanadaFilingSums.QuebecAccount(row.Employer), employerGroup);
        AddField("EmployerName", S["Employer name"], DataFieldType.Text, row => row.Employer?.LegalName ?? row.Employer?.Name, employerGroup);
        AddField("StaffMemberId", S["Staff member ID"], DataFieldType.Text, row => row.Person.StaffMemberId, person);
        AddField("SinEnding", S["Social insurance number, last digits"], DataFieldType.Text, row => row.Person.TaxIdHint, person);
        AddField("FirstName", S["Given name"], DataFieldType.Text, row => CanadaFilingSums.Names(row.Person.Name).First, person);
        AddField("LastName", S["Surname"], DataFieldType.Text, row => CanadaFilingSums.Names(row.Person.Name).Last, person);
        AddField("Address", S["Address"], DataFieldType.Text, row => row.Profile?.HomeAddress?.AddressLine1, person);
        AddField("City", S["City"], DataFieldType.Text, row => row.Profile?.HomeAddress?.City, person);
        AddField("Province", S["Province"], DataFieldType.Text, row => row.Profile?.HomeAddress?.Region?.ToUpperInvariant(), person);
        AddField("PostalCode", S["Postal code"], DataFieldType.Text, row => row.Profile?.HomeAddress?.PostalCode, person);

        foreach (var box in Boxes)
        {
            AddField("Box" + box.Replace(".", string.Empty, StringComparison.Ordinal), S["Box {0}", box], DataFieldType.Decimal, row => row.Person.Boxes.GetValueOrDefault(box), boxes);
        }
    }

    /// <inheritdoc />
    public override async Task<bool> CanReadAsync(DataSourceContext context, CancellationToken cancellationToken = default)
        => !(await _reader.GetScopeAsync(context?.User, PayrollPermissions.ExportPayrollData, cancellationToken)).IsEmpty;

    /// <inheritdoc />
    protected override async IAsyncEnumerable<T4SlipRow> LoadAsync(DataSourceQuery query, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // The rows are the reader's employers' only, so a stored result of this read is that reader's alone.
        ReportRowScope.MarkRestricted(query?.Context);

        var scope = await _reader.GetScopeAsync(query?.Context?.User, PayrollPermissions.ExportPayrollData, cancellationToken);

        if (scope.IsEmpty)
        {
            yield break;
        }

        foreach (var filing in CanadaSlipFilings.Current(await _filings.ListByEmployersAsync(scope.All ? null : [.. scope.EmployerIds], cancellationToken), CanadaTaxForms.FormRl1, query))
        {
            var employer = await _employers.FindByIdAsync(filing.EmployerId, cancellationToken);
            var corrected = string.IsNullOrEmpty(filing.AmendsId) ? null : await _filings.FindByIdAsync(filing.AmendsId, cancellationToken);

            foreach (var (type, person, _) in CanadaSlips.List(filing, corrected))
            {
                var profile = string.IsNullOrEmpty(person.ProfileId) ? null : await _profiles.FindByIdAsync(person.ProfileId, cancellationToken);

                yield return new T4SlipRow(filing, person, employer, profile, null, type);
            }
        }
    }
}
