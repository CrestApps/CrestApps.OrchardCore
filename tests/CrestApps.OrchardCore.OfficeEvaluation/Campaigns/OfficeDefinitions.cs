using System.Reflection;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.OfficeEvaluation.Running;
using CrestApps.OrchardCore.OfficeEvaluation.Tasks;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CrestApps.OrchardCore.OfficeEvaluation.Campaigns;

/// <summary>
/// Describes what a campaign measures: the site with its tools and agents, the company and the tasks.
/// </summary>
public static class OfficeDefinitions
{
    /// <summary>
    /// Describes a campaign on a site.
    /// </summary>
    /// <param name="site">The site, with a model.</param>
    /// <param name="set">The tasks.</param>
    /// <param name="commit">The commit of the product.</param>
    /// <param name="runs">How often every task is run.</param>
    /// <param name="caps">How much a run may use.</param>
    /// <returns>The description.</returns>
    public static async Task<CampaignDescription> DescribeAsync(OfficeSite site, OfficeTaskSet set, string commit, int runs, RunCaps caps)
    {
        ArgumentNullException.ThrowIfNull(site);
        ArgumentNullException.ThrowIfNull(set);
        ArgumentException.ThrowIfNullOrEmpty(commit);

        return new CampaignDescription
        {
            Model = site.Model.Name,
            Commit = commit,
            Packages = new SortedDictionary<string, string>(StringComparer.Ordinal)
            {
                ["CrestApps.Core.AI"] = GetVersion(typeof(IAIProfileManager).Assembly),
                ["Microsoft.Extensions.AI"] = GetVersion(typeof(AITool).Assembly),
                ["OrchardCore"] = GetVersion(typeof(global::OrchardCore.Modules.IClock).Assembly),
            },
            Moment = site.Options.Moment,
            Company = site.Start.ComputeHash(),
            Runs = runs,
            Caps = caps ?? new RunCaps(),
            Tasks = ToSorted(set.Tasks.Select(task => KeyValuePair.Create(task.Id, new CampaignTask(task.Family, task.Scenario, CampaignFolder.ComputeHash(task))))),
            Rules = CampaignFolder.ComputeHash(set.Rules),
            Definitions = await site.Host.InTenantAsync(OfficeSite.Tenant, HashDefinitionsAsync),
        };
    }

    private static async Task<IReadOnlyDictionary<string, string>> HashDefinitionsAsync(IServiceProvider services)
    {
        var tools = services.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value.Tools.Keys
            .Select(name => (Name: name, Tool: services.GetKeyedService<AITool>(name)))
            .Where(entry => entry.Tool is not null)
            .Select(entry => KeyValuePair.Create(entry.Name, CampaignFolder.ComputeHash(new { entry.Tool.Description, Schema = (entry.Tool as AIFunctionDeclaration)?.JsonSchema })));

        // The ids and dates of a profile are others on every site, and only what the model is told counts.
        var profiles = services.GetRequiredService<IAIProfileManager>();
        var agents = (await profiles.GetAsync(AIProfileType.Agent)).Concat(await profiles.GetAsync(AIProfileType.Chat))
            .Select(profile => KeyValuePair.Create($"agent {profile.Name}", CampaignFolder.ComputeHash(new { profile.Description, profile.PromptTemplate, profile.Properties })));

        return ToSorted(tools.Concat(agents));
    }

    private static SortedDictionary<string, T> ToSorted<T>(IEnumerable<KeyValuePair<string, T>> entries)
        => new(entries.ToDictionary(StringComparer.Ordinal), StringComparer.Ordinal);

    private static string GetVersion(Assembly assembly)
        => assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? assembly.GetName().Version?.ToString();
}
