using CrestApps.OrchardCore.Payroll.Core.TaxForms;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Teams.Services;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// Loads what a filing is prepared from: the employer's final statements with pay dates in the period (a tax
/// that corrects an earlier pay with that pay), the people's
/// profiles and work sites, the pay codes and the deposits.
/// </summary>
public sealed class PayrollFilingContextLoader
{
    private readonly PayStatementStore _statements;
    private readonly IPayProfileManager _profiles;
    private readonly IPayCodeManager _codes;
    private readonly IPayCodeStateRuleManager _stateRules;
    private readonly ITaxDepositManager _deposits;
    private readonly IEmployerManager _employers;
    private readonly ITeamManager _teams;

    /// <summary>
    /// Initializes a new instance of the <see cref="PayrollFilingContextLoader"/> class.
    /// </summary>
    /// <param name="statements">The pay statements.</param>
    /// <param name="profiles">The pay profiles.</param>
    /// <param name="codes">The pay codes.</param>
    /// <param name="stateRules">The pay that states count differently.</param>
    /// <param name="deposits">The deposits.</param>
    /// <param name="employers">The employers.</param>
    /// <param name="teamsFeature">Says that work sites are teams, when the Teams feature is on.</param>
    /// <param name="teams">The teams, when that feature is on.</param>
    public PayrollFilingContextLoader(
        PayStatementStore statements,
        IPayProfileManager profiles,
        IPayCodeManager codes,
        IPayCodeStateRuleManager stateRules,
        ITaxDepositManager deposits,
        IEmployerManager employers,
        IEnumerable<PayrollTeamsFeature> teamsFeature,
        IEnumerable<ITeamManager> teams)
    {
        _statements = statements;
        _profiles = profiles;
        _codes = codes;
        _stateRules = stateRules;
        _deposits = deposits;
        _employers = employers;
        _teams = teamsFeature.Any() ? teams.LastOrDefault() : null;
    }

    /// <summary>
    /// Loads a period.
    /// </summary>
    /// <param name="employer">The employer.</param>
    /// <param name="filing">The filing.</param>
    /// <param name="from">The first pay date.</param>
    /// <param name="to">The last pay date.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The context.</returns>
    public async Task<PayrollFilingContext> LoadAsync(Employer employer, PayrollFiling filing, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var employerId = employer.ItemId;
        var statements = await _statements.ListByTaxDayAsync(employerId, from, to, cancellationToken);
        var later = await _statements.ListByTaxDayAsync(employerId, to.AddDays(1), to.AddDays(PayrollFilingSums.DaysAfter), cancellationToken);
        var profiles = new Dictionary<string, EmployeePayProfile>(StringComparer.Ordinal);
        var workJurisdictions = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);

        foreach (var profileId in statements.Concat(later).Select(statement => statement.ProfileId).Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal))
        {
            if (await _profiles.FindByIdAsync(profileId, cancellationToken) is { } profile)
            {
                profiles[profileId] = profile;

                // The state chosen for their unemployment insurance comes before that of the work site.
                var jurisdictions = await PayrollWorkSites.JurisdictionsAsync(_teams, _employers, profile, employer, cancellationToken);

                workJurisdictions[profileId] = string.IsNullOrEmpty(profile.UnemploymentJurisdiction) ? jurisdictions : [profile.UnemploymentJurisdiction, .. jurisdictions];
            }
        }

        return new PayrollFilingContext
        {
            Employer = employer,
            Filing = filing,
            From = from,
            To = to,
            Statements = statements,
            LaterStatements = later,
            Codes = (await _codes.GetAllAsync(cancellationToken)).ToDictionary(code => code.ItemId, StringComparer.Ordinal),
            StateRules = await _stateRules.ListAsync(cancellationToken),
            Profiles = profiles,
            WorkJurisdictions = workJurisdictions,
            Deposits = await _deposits.ListAsync(employerId, from, to, cancellationToken),
        };
    }
}
