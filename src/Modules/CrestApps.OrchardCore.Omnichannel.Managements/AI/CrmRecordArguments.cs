using CrestApps.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Managements.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Omnichannel.Managements.AI;

/// <summary>
/// Finds the lead statuses, sources, ratings and opportunity stages people name in a chat. What isn't found is refused with
/// the names there are, so the next call can use one.
/// </summary>
internal static class CrmRecordArguments
{
    /// <summary>
    /// Finds a lead status.
    /// </summary>
    /// <param name="services">The services of the call.</param>
    /// <param name="reference">The name or the id.</param>
    /// <returns>The id, or why there is none.</returns>
    public static async Task<(string Id, string Problem)> FindLeadStatusAsync(IServiceProvider services, string reference)
    {
        var statuses = (await services.GetRequiredService<INamedCatalog<LeadStatus>>().GetAllAsync()).OrderBy(status => status.Order).ToArray();

        return Find(statuses.Select(status => (status.ItemId, status.Name)), reference, "a lead status");
    }

    /// <summary>
    /// Finds a lead source.
    /// </summary>
    /// <param name="services">The services of the call.</param>
    /// <param name="reference">The name or the id.</param>
    /// <returns>The id, or why there is none.</returns>
    public static async Task<(string Id, string Problem)> FindLeadSourceAsync(IServiceProvider services, string reference)
    {
        var names = await services.GetRequiredService<LeadSourceProvider>().GetNamesAsync();

        return Find(names.Select(entry => (entry.Key, entry.Value)), reference, "a lead source");
    }

    /// <summary>
    /// Finds a rating.
    /// </summary>
    /// <param name="services">The services of the call.</param>
    /// <param name="reference">The rating.</param>
    /// <returns>The value leads store, or why there is none.</returns>
    public static async Task<(string Value, string Problem)> FindRatingAsync(IServiceProvider services, string reference)
    {
        var ratings = services.GetRequiredService<LeadRatingProvider>();

        return await ratings.NormalizeAsync(reference) is { } value
            ? (value, null)
            : (null, $"'{reference}' is not a rating. The ratings are: {string.Join(", ", (await ratings.GetOptionsAsync()).Select(option => option.Name))}.");
    }

    /// <summary>
    /// Finds an opportunity stage.
    /// </summary>
    /// <param name="stages">The stages to look in.</param>
    /// <param name="reference">The name or the id.</param>
    /// <returns>The id, or why there is none.</returns>
    public static (string Id, string Problem) FindStage(IEnumerable<OpportunityStage> stages, string reference)
        => Find(stages.OrderBy(stage => stage.Order).Select(stage => (stage.ItemId, stage.Name)), reference, "an opportunity stage");

    private static (string Id, string Problem) Find(IEnumerable<(string Id, string Name)> entries, string reference, string what)
    {
        var all = entries.ToArray();
        var found = all.Where(entry => entry.Id == reference).Concat(all.Where(entry => string.Equals(entry.Name, reference, StringComparison.OrdinalIgnoreCase))).FirstOrDefault();

        return found.Id is null
            ? (null, $"'{reference}' is not {what}. There are: {(all.Length == 0 ? "none" : string.Join(", ", all.Select(entry => entry.Name)))}.")
            : (found.Id, null);
    }
}
