using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Programs.Models;
using CrestApps.OrchardCore.Learning.Programs.Services;
using CrestApps.OrchardCore.Staff.Core.Services;
using CrestApps.OrchardCore.Users;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Learning.Programs.AI;

/// <summary>
/// Finds the rule a tool call names, and names the people of a result.
/// </summary>
internal static class RequiredLearningAIRecords
{
    /// <summary>
    /// The description of the argument that names a rule.
    /// </summary>
    public const string RuleDescription = "The required-training rule: its name or id, or the title of what it requires, such as 'Forklift safety'.";

    /// <summary>
    /// Finds the rule a text names: by its id, its name, or the title of what it requires.
    /// </summary>
    /// <param name="services">The services of the call.</param>
    /// <param name="reference">The text.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The rule, or a sentence that says why there isn't one.</returns>
    public static async Task<(LearningRequirement Rule, string Problem)> FindRuleAsync(IServiceProvider services, string reference, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(reference))
        {
            return (null, "give the rule: its name or id, from listRecords with kind learningRequirement.");
        }

        var all = await services.GetRequiredService<IRequiredLearningService>().ListAsync(cancellationToken);

        if (all.FirstOrDefault(rule => rule.ItemId == reference) is { } byId)
        {
            return (byId, null);
        }

        var found = all.Where(rule => string.Equals(rule.Name?.Trim(), reference, StringComparison.OrdinalIgnoreCase)).ToList();

        if (found.Count == 0)
        {
            var rules = services.GetRequiredService<RequiredLearningRules>();

            foreach (var rule in all)
            {
                if (string.Equals(await rules.GetTargetNameAsync(rule, cancellationToken), reference, StringComparison.OrdinalIgnoreCase))
                {
                    found.Add(rule);
                }
            }
        }

        return found.Count switch
        {
            1 => (found[0], null),
            0 => (null, $"no rule has the name or id '{reference}'. {(all.Count == 0 ? "There are no rules yet." : $"The rules are: {Names(all)}.")}"),
            _ => (null, $"more than one rule fits '{reference}'. Give the id of one: {Names(found)}."),
        };

        static string Names(IReadOnlyCollection<LearningRequirement> rules)
            => string.Join(", ", rules.Take(20).Select(rule => $"{rule.Name} ({rule.ItemId})"));
    }

    /// <summary>
    /// Gets the names of people by user id.
    /// </summary>
    /// <param name="services">The services of the call.</param>
    /// <param name="userIds">The user ids.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The people who still have an account.</returns>
    public static async Task<IReadOnlyDictionary<string, UserSearchResult>> GetPeopleAsync(IServiceProvider services, IEnumerable<string> userIds, CancellationToken cancellationToken)
        => (await services.GetRequiredService<PersonLookup>().GetPeopleAsync([.. userIds.Distinct(StringComparer.Ordinal)], cancellationToken))
            .ToDictionary(user => user.UserId, StringComparer.Ordinal);

    /// <summary>
    /// Gets how a person is shown: the name with the user name.
    /// </summary>
    /// <param name="people">The people by user id.</param>
    /// <param name="userId">The user id.</param>
    /// <returns>The name.</returns>
    public static string NameOf(IReadOnlyDictionary<string, UserSearchResult> people, string userId)
        => !people.TryGetValue(userId, out var person)
            ? userId
            : string.IsNullOrWhiteSpace(person.DisplayName) || person.DisplayName == person.UserName ? person.UserName : $"{person.DisplayName} ({person.UserName})";
}
