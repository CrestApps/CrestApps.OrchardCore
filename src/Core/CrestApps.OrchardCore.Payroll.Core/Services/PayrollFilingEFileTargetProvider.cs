using System.Globalization;
using System.Security.Claims;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// Makes a payroll filing a document e-filing can file: its file, the agency's answer and the confirmation number are
/// kept with it, and an accepted filing is marked as filed.
/// </summary>
public sealed class PayrollFilingEFileTargetProvider : IEFileTargetProvider
{
    private readonly IPayrollFilingManager _filings;
    private readonly IPayrollFilingService _service;
    private readonly IEmployerManager _employers;
    private readonly IPayrollScopeService _scope;
    private readonly ILocalClock _localClock;
    private readonly IStringLocalizerFactory _localizerFactory;
    private readonly AdminOptions _adminOptions;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="PayrollFilingEFileTargetProvider"/> class.
    /// </summary>
    /// <param name="filings">The filings.</param>
    /// <param name="service">Marks a filing as filed.</param>
    /// <param name="employers">The employers.</param>
    /// <param name="scope">Says which employers a user may work with.</param>
    /// <param name="localClock">The site's clock, for its day.</param>
    /// <param name="localizerFactory">Localizes the names of the forms.</param>
    /// <param name="adminOptions">The admin's address.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public PayrollFilingEFileTargetProvider(
        IPayrollFilingManager filings,
        IPayrollFilingService service,
        IEmployerManager employers,
        IPayrollScopeService scope,
        ILocalClock localClock,
        IStringLocalizerFactory localizerFactory,
        IOptions<AdminOptions> adminOptions,
        IStringLocalizer<PayrollFilingEFileTargetProvider> stringLocalizer)
    {
        _filings = filings;
        _service = service;
        _employers = employers;
        _scope = scope;
        _localClock = localClock;
        _localizerFactory = localizerFactory;
        _adminOptions = adminOptions.Value;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public string TargetType
        => PayrollConstants.FilingEFileTargetType;

    /// <inheritdoc />
    public async Task<EFileTarget> FindAsync(string id, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(id) || await _filings.FindByIdAsync(id, cancellationToken) is not { } filing)
        {
            return null;
        }

        var form = await _service.FindFormAsync(filing.Form, cancellationToken);
        var employer = await _employers.FindByIdAsync(filing.EmployerId, cancellationToken);
        var last = filing.Quarter == 0 ? new DateOnly(filing.Year, 12, 31) : new DateOnly(filing.Year, filing.Quarter * 3, 1).AddMonths(1).AddDays(-1);

        return new EFileTarget
        {
            Type = TargetType,
            Id = filing.ItemId,
            DisplayText = $"{(form is null ? filing.Form : _localizerFactory.Localize(form.DisplayName).Value)} {filing.Period} ({employer?.Name})",
            JurisdictionId = form?.Jurisdiction,
            IsPrivate = true,
            Form = filing.Form,
            NotFileableReason = filing.Status != PayrollFilingStatus.Draft
                ? S["The form is filed already."]
                : DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime) <= last
                    ? S["The period ends on {0}: file the form once it is over.", last.ToString("d", CultureInfo.CurrentCulture)]
                    : filing.OldValues.Count > 0
                        ? S["The filing uses values of an earlier year: {0}. Add this year's to the form and prepare the filing again.", string.Join(", ", filing.OldValues.Select(value => $"{value.Name} ({value.Year})"))]
                        : null,
            Url = $"~/{_adminOptions.AdminUrlPrefix}/payroll/filings/{filing.ItemId}",
            Document = filing,
        };
    }

    /// <inheritdoc />
    public Task<bool> CanFileAsync(ClaimsPrincipal user, EFileTarget target)
        => target?.Document is PayrollFiling filing ? _scope.AuthorizeAsync(user, PayrollPermissions.ManagePayrollFilings, filing.EmployerId) : Task.FromResult(false);

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> AcceptedAsync(EFileTarget target, EFileSubmission submission, DateOnly filedOn, ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(submission);

        if (target.Document is not PayrollFiling filing)
        {
            return [S["The document filed is not a payroll filing."]];
        }

        return [.. (await _service.MarkFiledAsync(filing, filedOn, submission.ConfirmationNumber, user, cancellationToken: cancellationToken)).Errors];
    }
}
