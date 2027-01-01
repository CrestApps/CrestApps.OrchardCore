using System.Text.Json;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Payroll.Core.UnitedStates;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// Writes Forms 940, 941, 943, 944 and 945 as TaxBandits takes them. The file kept with a submission has no PIN.
/// </summary>
public sealed class TaxBanditsEFileFormat : IEFileFormat
{
    private static readonly LocalizationSource _displayName = LocalizationSource.Create<TaxBanditsEFileFormat>("Federal payroll return");

    private static readonly JsonSerializerOptions _options = new()
    {
        WriteIndented = true,
    };

    private readonly IEmployerManager _employers;
    private readonly TaxBanditsKeysReader _keys;
    private readonly ITaxAgencyManager _agencies;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TaxBanditsEFileFormat"/> class.
    /// </summary>
    /// <param name="employers">The employers.</param>
    /// <param name="keys">Reads the keys of the account.</param>
    /// <param name="agencies">The tax agencies, for the limits of the Internal Revenue Service.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TaxBanditsEFileFormat(IEmployerManager employers, TaxBanditsKeysReader keys, ITaxAgencyManager agencies, IStringLocalizer<TaxBanditsEFileFormat> stringLocalizer)
    {
        _employers = employers;
        _keys = keys;
        _agencies = agencies;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public string Name
        => TaxBanditsConstants.FormatName;

    /// <inheritdoc />
    [JsonIgnore]
    public LocalizationSource DisplayName
        => _displayName;

    /// <inheritdoc />
    public bool CanFileByHand
        => false;

    /// <inheritdoc />
    public bool CanWrite(EFileTarget target)
        => TaxBanditsForms.CanFile(target?.Document as PayrollFiling);

    /// <inheritdoc />
    public async Task<EFilePayload> WriteAsync(EFileTarget target, EFileSubmission submission, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(submission);

        var payload = new EFilePayload { ContentType = "application/json" };

        if (!CanWrite(target) || target.Document is not PayrollFiling filing || await _employers.FindByIdAsync(filing.EmployerId, cancellationToken) is not { } employer)
        {
            payload.Problems.Add(S["The document is not a payroll filing TaxBandits files."]);

            return payload;
        }

        if (await _keys.GetAsync(submission.IsTest) is null)
        {
            payload.Problems.Add(submission.IsTest
                ? S["TaxBandits takes no tests yet: enter the keys of the sandbox under 'Settings' › 'TaxBandits'."]
                : S["TaxBandits is not set up: enter the live keys under 'Settings' › 'TaxBandits'."]);
        }

        var agency = await _agencies.FindAsync(UnitedStatesTaxForms.Jurisdiction, FederalLiabilitySchedule.GroupOf(filing.Form), cancellationToken);

        if (agency is null)
        {
            payload.Problems.Add(S["The deposit rules of the Internal Revenue Service aren't on record. Run the recipe 'United States payroll taxes: the agencies and their deposit rules'."]);
        }

        var content = new TaxBanditsReturnWriter(filing, submission.Options, payload.Problems, agency?.WithReturnBelow, S).Write(employer, employer.GetTaxBanditsSettings());

        payload.FileName = $"{filing.Form}-{filing.Year}{(filing.Quarter == 0 ? string.Empty : $"-Q{filing.Quarter}")}-TaxBandits.json";
        payload.Content = JsonSerializer.SerializeToUtf8Bytes(content, _options);

        return payload;
    }
}
