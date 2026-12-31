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
    /// <param name="taxIds">Reads the social security numbers.</param>
    public StateWageCsvFileFormat(IDataProtectionProvider dataProtection, ILocalClock localClock, FileTaxIdReader taxIds = null)
        : base(dataProtection, localClock, csv: true, taxIds)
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
