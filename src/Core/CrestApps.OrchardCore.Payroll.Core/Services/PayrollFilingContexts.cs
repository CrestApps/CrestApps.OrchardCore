using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// Loads what a filing is prepared from: the employer's final statements with pay dates in the period, the people's
/// profiles and work sites, the pay codes and the deposits.
/// </summary>
internal static class PayrollFilingContexts
{
    /// <summary>
    /// Loads a period.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="employer">The employer.</param>
    /// <param name="filing">The filing.</param>
    /// <param name="from">The first pay date.</param>
    /// <param name="to">The last pay date.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The context.</returns>
    public static async Task<PayrollFilingContext> ForPeriodAsync(IServiceProvider services, Employer employer, PayrollFiling filing, DateOnly from, DateOnly to, CancellationToken cancellationToken)
    {
        var employerId = employer.ItemId;
        var fromDay = PayrollFilingDays.Day(from);
        var toDay = PayrollFilingDays.Day(to);
        var statements = (await services.GetRequiredService<PayStatementStore>().ListAsync(index => index.EmployerId == employerId && index.PayDay >= fromDay && index.PayDay <= toDay, cancellationToken))
            .Where(statement => statement.Status is not PayStatementStatus.Draft)
            .OrderBy(statement => statement.PayDate)
            .ToList();
        var manager = services.GetRequiredService<IPayProfileManager>();
        var profiles = new Dictionary<string, EmployeePayProfile>(StringComparer.Ordinal);
        var workJurisdictions = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);

        foreach (var profileId in statements.Select(statement => statement.ProfileId).Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal))
        {
            if (await manager.FindByIdAsync(profileId, cancellationToken) is { } profile)
            {
                profiles[profileId] = profile;

                // The state chosen for their unemployment insurance comes before that of the work site.
                var jurisdictions = await PayrollWorkSites.JurisdictionsAsync(services, profile, employer, cancellationToken);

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
            Codes = (await services.GetRequiredService<IPayCodeManager>().GetAllAsync(cancellationToken)).ToDictionary(code => code.ItemId, StringComparer.Ordinal),
            Profiles = profiles,
            WorkJurisdictions = workJurisdictions,
            Deposits = await services.GetRequiredService<ITaxDepositManager>().ListAsync(employerId, from, to, cancellationToken),
            Services = services,
        };
    }
}
