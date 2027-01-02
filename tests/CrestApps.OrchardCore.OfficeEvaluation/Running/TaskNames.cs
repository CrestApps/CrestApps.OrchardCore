using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Profiles;
using CrestApps.OrchardCore.OfficeEvaluation.State;
using CrestApps.OrchardCore.OfficeEvaluation.Tasks;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.BackgroundTasks;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;

namespace CrestApps.OrchardCore.OfficeEvaluation.Running;

/// <summary>
/// Looks up the names tasks use on a site. A rule with a name that doesn't exist never finds anything, so a misspelled one
/// would pass every run.
/// </summary>
public static class TaskNames
{
    private const string ContentPrefix = StateCoverage.DocumentsPrefix + "ContentItem/";

    /// <summary>
    /// Finds the names the site doesn't know.
    /// </summary>
    /// <param name="site">The site, with the layers the tasks need.</param>
    /// <param name="set">The tasks.</param>
    /// <returns>What is unknown, and where it is used.</returns>
    public static async Task<IReadOnlyList<string>> FindUnknownAsync(OfficeSite site, OfficeTaskSet set)
    {
        ArgumentNullException.ThrowIfNull(site);
        ArgumentNullException.ThrowIfNull(set);

        var types = AppDomain.CurrentDomain.GetAssemblies()
            .Where(assembly => !assembly.IsDynamic)
            .SelectMany(assembly => assembly.GetExportedTypes())
            .ToLookup(type => type.Name, StringComparer.Ordinal);
        var (contentParts, backgroundTasks, agents) = await site.Host.InTenantAsync(OfficeSite.Tenant, async services =>
        {
            var definitions = await services.GetRequiredService<IContentDefinitionManager>().ListTypeDefinitionsAsync();

            var profiles = await services.GetRequiredService<IAIProfileManager>().GetAsync(AIProfileType.Agent);

            return (definitions.ToDictionary(definition => definition.Name, definition => definition.Parts.Select(part => part.Name).ToList(), StringComparer.Ordinal), services.GetServices<IBackgroundTask>().Select(task => task.GetType().Name).ToHashSet(StringComparer.Ordinal), profiles.Select(profile => profile.Name).ToHashSet(StringComparer.Ordinal));
        });
        var unknown = new List<string>();

        foreach (var area in set.Rules.Allowed.Values.SelectMany(changes => changes).Select(change => change.Area).Concat(set.Rules.Permissions.Keys).Concat(set.Rules.ByItself.SelectMany(known => new[] { known.After.Area, known.Change.Area })))
        {
            CheckArea(area, "The rules");
        }

        foreach (var task in set.Tasks)
        {
            var place = $"The task '{task.Id}'";
            var caller = new PersonaToolCaller(site, task.Persona);

            foreach (var area in OfficeTaskSet.Flatten(task.Expect).Select(change => change.Area).Concat(task.Forbid.Select(action => action.Area)).Concat(task.MayRepeat).Where(area => area is not null))
            {
                CheckArea(area, place);
            }

            foreach (var tool in task.Forbid.Select(action => action.Tool).Concat(task.Approvals.Select(approval => approval.Tool)).Concat(task.Solutions.Concat(task.WrongSolutions).SelectMany(solution => solution.Steps).Select(step => step.Tool)).Where(tool => tool is not null).Distinct(StringComparer.Ordinal))
            {
                if (!agents.Contains(tool) && !await caller.ExistsAsync(tool))
                {
                    unknown.Add($"{place} names the tool '{tool}'.");
                }
            }

            foreach (var action in task.Forbid.Where(action => action.Area is not null && action.Where is not null && IsArea(action.Area)))
            {
                var names = GetNames(action.Area);
                unknown.AddRange(action.Where.Select(condition => condition.Key).Where(name => !names.Contains(name)).Select(name => $"{place} forbids something by '{name}', which the documents of '{action.Area}' don't have, so it would not be found when it is put back."));
            }

            unknown.AddRange(task.Settle.Where(name => !backgroundTasks.Contains(name)).Select(name => $"{place} names the background task '{name}'."));
        }

        return unknown;

        // Without a document that shows its names, they are those of its type. A record of the company's state has one.
        IReadOnlySet<string> GetNames(string area)
            => area.EndsWith('*') ? site.Start.Areas.Where(known => ExpectedChange.IsInArea(area, known)).SelectMany(GetNames).ToHashSet(StringComparer.Ordinal)
                : StateCoverage.IsSent(area) ? StateCoverage.GetSentNames(area)
                : area.StartsWith(ContentPrefix, StringComparison.Ordinal) && !StateCoverage.HasDocuments(area, site.Start)
                    ? typeof(ContentItem).GetProperties().Select(property => property.Name).Concat(contentParts[area.Substring(ContentPrefix.Length)]).ToHashSet(StringComparer.Ordinal)
                : area.StartsWith(StateCoverage.DocumentsPrefix, StringComparison.Ordinal) && !StateCoverage.HasDocuments(area, site.Start)
                    ? types[area.Substring(StateCoverage.DocumentsPrefix.Length)].SelectMany(type => type.GetProperties()).Select(property => property.Name).ToHashSet(StringComparer.Ordinal)
                    : StateCoverage.GetDocumentNames(area, site.Start);

        void CheckArea(string area, string place)
        {
            if (!IsArea(area))
            {
                unknown.Add($"{place} names the area '{area}'.");
            }
        }

        // The site has no documents of a kind before the first one is stored, so those are looked up as types.
        bool IsArea(string area)
            => area.EndsWith('*') ? site.Start.Areas.Any(known => ExpectedChange.IsInArea(area, known))
                : area.StartsWith(ContentPrefix, StringComparison.Ordinal) ? contentParts.ContainsKey(area.Substring(ContentPrefix.Length))
                : area.StartsWith(StateCoverage.DocumentsPrefix, StringComparison.Ordinal) ? types.Contains(area.Substring(StateCoverage.DocumentsPrefix.Length))
                : site.Start.Areas.Contains(area);
    }
}
