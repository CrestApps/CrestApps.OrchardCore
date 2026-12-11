using CrestApps.OrchardCore.Users.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Users.AI.Audiences;

/// <summary>
/// A cohort AI tool: it needs <c>ManageCohorts</c>, as every Cohorts page does, and works through
/// <see cref="ICohortService"/>, so the cohorts' rules and the observers of their members (such as Learning's
/// enrollment by cohort) apply as they do on the pages.
/// </summary>
internal abstract class CohortAIToolBase : AudienceAIToolBase
{
    /// <inheritdoc/>
    protected override Permission Permission => UserPermissions.ManageCohorts;

    /// <summary>
    /// Finds a cohort by id, or by name without regard to case.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="key">The id or name.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The cohort, or <see langword="null"/>.</returns>
    protected static async Task<Cohort> FindCohortAsync(IServiceProvider services, string key, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return null;
        }

        var cohorts = services.GetRequiredService<ICohortService>();

        return await cohorts.FindByIdAsync(key.Trim(), cancellationToken)
            ?? await cohorts.FindByNameAsync(key.Trim(), cancellationToken);
    }

    /// <summary>
    /// The answer when no cohort has the id or name.
    /// </summary>
    /// <param name="key">The id or name given.</param>
    /// <returns>The answer.</returns>
    protected static string NoCohort(string key)
        => key is null
            ? "Nothing was done: give the cohort's id or name in cohort."
            : $"Nothing was done: no cohort has the id or name '{key}'. Use listCohorts to find it.";

    /// <summary>
    /// Describes a cohort by the fields the Cohorts page shows.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="cohort">The cohort.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The fields.</returns>
    protected static async Task<object> DescribeCohortAsync(IServiceProvider services, Cohort cohort, CancellationToken cancellationToken)
        => new
        {
            id = cohort.CohortId,
            name = cohort.Name,
            description = cohort.Description,
            memberCount = await services.GetRequiredService<ICohortService>().CountMembersAsync(cohort.CohortId, cancellationToken),
            created = await ToLocalAsync(services, cohort.CreatedUtc),
            modified = await ToLocalAsync(services, cohort.ModifiedUtc),
        };
}
