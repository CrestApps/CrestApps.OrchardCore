using CrestApps.Core;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Teams.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Payroll.Core.Services;

/// <summary>
/// Reads where a person works for payroll: the jurisdictions of their work site team (Payroll's card on the team,
/// with the Teams feature on), else the employer's own work jurisdictions (a business with one location).
/// </summary>
public static class PayrollWorkSites
{
    /// <summary>
    /// Gets the jurisdictions of a person's work site: the work site team's when it has any, else the employer's
    /// <see cref="Employer.WorkJurisdictions"/>, else none.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="profile">The pay profile.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The jurisdictions, such as CA-ON.</returns>
    public static Task<List<string>> JurisdictionsAsync(IServiceProvider services, EmployeePayProfile profile, CancellationToken cancellationToken = default)
        => JurisdictionsAsync(services, profile, null, cancellationToken);

    /// <summary>
    /// Gets the jurisdictions of a person's work site: the work site team's when it has any, else the employer's
    /// <see cref="Employer.WorkJurisdictions"/>, else none.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="profile">The pay profile.</param>
    /// <param name="employer">The profile's employer when the caller has it, or <see langword="null"/> to read it.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The jurisdictions, such as CA-ON.</returns>
    public static Task<List<string>> JurisdictionsAsync(IServiceProvider services, EmployeePayProfile profile, Employer employer, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(profile);

        return JurisdictionsAsync(Teams(services), services.GetService<IEmployerManager>(), profile, employer, cancellationToken);
    }

    /// <summary>
    /// Gets the jurisdictions of a person's work site: the work site team's when it has any, else the employer's
    /// <see cref="Employer.WorkJurisdictions"/>, else none.
    /// </summary>
    /// <param name="teams">The teams, or <see langword="null"/> when work sites aren't teams.</param>
    /// <param name="employers">The employers, to read the profile's when it isn't given; or <see langword="null"/>.</param>
    /// <param name="profile">The pay profile.</param>
    /// <param name="employer">The profile's employer when the caller has it, or <see langword="null"/> to read it.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The jurisdictions, such as CA-ON.</returns>
    public static async Task<List<string>> JurisdictionsAsync(ITeamManager teams, IEmployerManager employers, EmployeePayProfile profile, Employer employer, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var team = await TeamJurisdictionsAsync(teams, profile.WorkSiteTeamId, cancellationToken);

        if (team.Count > 0)
        {
            return team;
        }

        if (employer is null && !string.IsNullOrEmpty(profile.EmployerId) && employers is not null)
        {
            employer = await employers.FindByIdAsync(profile.EmployerId, cancellationToken);
        }

        return [.. (employer?.WorkJurisdictions ?? []).Where(jurisdiction => !string.IsNullOrEmpty(jurisdiction))];
    }

    /// <summary>
    /// Gets the jurisdictions of site teams, for the ones that have any.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="siteTeamIds">The site teams.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The jurisdictions, by site team.</returns>
    public static async Task<IReadOnlyDictionary<string, IList<string>>> OfSitesAsync(IServiceProvider services, IEnumerable<string> siteTeamIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(siteTeamIds);

        var result = new Dictionary<string, IList<string>>(StringComparer.Ordinal);
        var teams = Teams(services);

        foreach (var id in siteTeamIds.Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal))
        {
            if (await TeamJurisdictionsAsync(teams, id, cancellationToken) is { Count: > 0 } jurisdictions)
            {
                result[id] = jurisdictions;
            }
        }

        return result;
    }

    // The teams, when Payroll's card on them is on.
    private static ITeamManager Teams(IServiceProvider services)
        => services.GetService<PayrollTeamsFeature>() is null ? null : services.GetService<ITeamManager>();

    private static async Task<List<string>> TeamJurisdictionsAsync(ITeamManager teams, string siteTeamId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(siteTeamId) || teams is null
            || await teams.FindByIdAsync(siteTeamId, cancellationToken) is not { } site
            || !site.TryGet<PayrollTeamSettings>(out var settings) || settings is null)
        {
            return [];
        }

        return [.. (settings.Jurisdictions ?? []).Where(jurisdiction => !string.IsNullOrEmpty(jurisdiction))];
    }
}
