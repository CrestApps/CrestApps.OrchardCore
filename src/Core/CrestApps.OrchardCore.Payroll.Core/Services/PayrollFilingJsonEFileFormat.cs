using System.Text.Json;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// Writes the figures of any payroll filing as a JSON file: the employer and its account, the period and the boxes. It is
/// what the manual channel hands over until a form has the agency's own format. People's statements are only counted:
/// their names, addresses and tax ids stay out of the file kept with a submission.
/// </summary>
public sealed class PayrollFilingJsonEFileFormat : IEFileFormat
{
    /// <summary>
    /// The stored name.
    /// </summary>
    public const string FormatName = "PayrollFilingJson";

    private static readonly LocalizationSource _displayName = LocalizationSource.Create<PayrollFilingJsonEFileFormat>("Payroll filing (JSON)");

    private static readonly JsonSerializerOptions _options = new()
    {
        WriteIndented = true,
    };

    private readonly IEmployerManager _employers;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="PayrollFilingJsonEFileFormat"/> class.
    /// </summary>
    /// <param name="employers">The employers.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public PayrollFilingJsonEFileFormat(IEmployerManager employers, IStringLocalizer<PayrollFilingJsonEFileFormat> stringLocalizer)
    {
        _employers = employers;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public string Name
        => FormatName;

    /// <inheritdoc />
    [JsonIgnore]
    public LocalizationSource DisplayName
        => _displayName;

    /// <inheritdoc />
    public bool CanWrite(EFileTarget target)
        => target?.Document is PayrollFiling;

    /// <inheritdoc />
    public async Task<EFilePayload> WriteAsync(EFileTarget target, EFileSubmission submission, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(target);

        var payload = new EFilePayload { ContentType = "application/json" };

        if (target.Document is not PayrollFiling filing || await _employers.FindByIdAsync(filing.EmployerId, cancellationToken) is not { } employer)
        {
            payload.Problems.Add(S["The document is not a payroll filing of an employer."]);

            return payload;
        }

        var account = employer.Registrations.FirstOrDefault(registration =>
            string.Equals(registration.Jurisdiction, target.JurisdictionId, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(registration.AccountId))?.AccountId;

        if (account is null)
        {
            payload.Problems.Add(S["The employer has no account ID for {0}: add the one the agency gave to its tax registrations.", target.JurisdictionId]);
        }

        payload.FileName = $"{filing.Form}-{filing.Year}{(filing.Quarter == 0 ? string.Empty : $"-Q{filing.Quarter}")}{(string.IsNullOrEmpty(filing.AmendsId) ? string.Empty : "-amended")}.json";
        payload.Content = JsonSerializer.SerializeToUtf8Bytes(new
        {
            filing.Form,
            Jurisdiction = target.JurisdictionId,
            Employer = employer.PrintedName,
            AccountId = account,
            filing.Year,
            filing.Quarter,
            Amends = !string.IsNullOrEmpty(filing.AmendsId),
            employer.Currency,
            filing.Boxes,
            People = filing.People.Count,
        }, _options);

        return payload;
    }
}
