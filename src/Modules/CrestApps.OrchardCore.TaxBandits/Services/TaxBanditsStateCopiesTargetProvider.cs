using System.Globalization;
using System.Security.Claims;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.TaxBandits.Models;
using CrestApps.OrchardCore.Taxation.Models;
using CrestApps.OrchardCore.Taxation.Services;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.TaxBandits.Services;

/// <summary>
/// Makes one state's copies of the year's Forms W-2 or 1099-NEC a document of its own for e-filing, with its own submissions and
/// answers. The filing they come from is marked as filed by the federal agency's answer only.
/// </summary>
internal sealed class TaxBanditsStateCopiesTargetProvider : IEFileTargetProvider
{
    private readonly string _state;
    private readonly IPayrollFilingManager _filings;
    private readonly IEmployerManager _employers;
    private readonly IPayrollScopeService _scope;
    private readonly TaxBanditsCorrectionReader _corrections;
    private readonly ILocalClock _localClock;
    private readonly AdminOptions _adminOptions;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TaxBanditsStateCopiesTargetProvider"/> class.
    /// </summary>
    /// <param name="state">The state's two letters.</param>
    /// <param name="filings">The filings.</param>
    /// <param name="employers">The employers.</param>
    /// <param name="scope">Says which employers a user may work with.</param>
    /// <param name="corrections">Reads the states to correct of amended forms.</param>
    /// <param name="localClock">The site's clock, for its day.</param>
    /// <param name="adminOptions">The admin's address.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TaxBanditsStateCopiesTargetProvider(
        string state,
        IPayrollFilingManager filings,
        IEmployerManager employers,
        IPayrollScopeService scope,
        TaxBanditsCorrectionReader corrections,
        ILocalClock localClock,
        IOptions<AdminOptions> adminOptions,
        IStringLocalizer<TaxBanditsStateCopiesTargetProvider> stringLocalizer)
    {
        _state = state;
        _filings = filings;
        _employers = employers;
        _scope = scope;
        _corrections = corrections;
        _localClock = localClock;
        _adminOptions = adminOptions.Value;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public string TargetType
        => TaxBanditsStateCopies.TargetTypeOf(_state);

    /// <inheritdoc />
    public async Task<EFileTarget> FindAsync(string id, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(id) || await _filings.FindByIdAsync(id, cancellationToken) is not { } filing || !TaxBanditsForms.SendsTo(_state, filing) || !(await _corrections.ListStatesAsync(filing, cancellationToken)).Contains(_state, StringComparer.Ordinal))
        {
            return null;
        }

        var employer = await _employers.FindByIdAsync(filing.EmployerId, cancellationToken);
        var last = new DateOnly(filing.Year, 12, 31);

        return new EFileTarget
        {
            Type = TargetType,
            Id = filing.ItemId,
            DisplayText = (TaxBanditsForms.IsContractors(filing), string.IsNullOrEmpty(filing.AmendsId)) switch
            {
                (true, true) => S["Copies of Forms 1099-NEC for {0} {1} ({2})", _state, filing.Period, employer?.Name],
                (true, false) => S["Corrections of Forms 1099-NEC for {0} {1} ({2})", _state, filing.Period, employer?.Name],
                (false, true) => S["Copies of Forms W-2 for {0} {1} ({2})", _state, filing.Period, employer?.Name],
                _ => S["Corrections of Forms W-2 for {0} {1} ({2})", _state, filing.Period, employer?.Name],
            },
            JurisdictionId = $"US-{_state}",
            IsPrivate = true,
            Form = filing.Form,
            NotFileableReason = DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime) <= last
                ? S["The period ends on {0}: send the copies once it is over.", last.ToString("d", CultureInfo.CurrentCulture)]
                : filing.Status == PayrollFilingStatus.Draft && filing.OldValues.Count > 0
                    ? S["The filing uses values of an earlier year: {0}. Add this year's to the form and prepare the filing again.", string.Join(", ", filing.OldValues.Select(value => $"{value.Name} ({value.Year})"))]
                    : null,
            Url = $"~/{_adminOptions.AdminUrlPrefix}/payroll/filings/{filing.ItemId}/state-copies/{_state}",
            Document = new TaxBanditsStateCopies(filing, _state),
        };
    }

    /// <inheritdoc />
    public Task<bool> CanFileAsync(ClaimsPrincipal user, EFileTarget target)
        => target?.Document is TaxBanditsStateCopies copies ? _scope.AuthorizeAsync(user, PayrollPermissions.ManagePayrollFilings, copies.Filing.EmployerId) : Task.FromResult(false);

    /// <inheritdoc />
    public Task<IReadOnlyList<string>> AcceptedAsync(EFileTarget target, EFileSubmission submission, DateOnly filedOn, ClaimsPrincipal user, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<string>>([]);
}
