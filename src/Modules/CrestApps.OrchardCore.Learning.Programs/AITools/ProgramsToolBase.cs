using CrestApps.OrchardCore.Learning.Core.AI;
using CrestApps.OrchardCore.Learning.Programs.Models;
using CrestApps.OrchardCore.Learning.Programs.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Learning.Programs.AITools;

/// <summary>
/// The base of the Learning Programs tools: finds a required-learning rule by its id or name, and a person's assignment
/// under a rule by its id or by the rule and the person.
/// </summary>
internal abstract class ProgramsToolBase : LearningToolBase
{
    /// <summary>
    /// Finds a rule by its id, or by its name when exactly one rule has it.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="idOrName">The rule's id or name.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The rule, or <see langword="null"/>.</returns>
    protected static async Task<LearningRequirement> FindRequirementAsync(IServiceProvider services, string idOrName, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(idOrName))
        {
            return null;
        }

        var requiredLearning = services.GetRequiredService<IRequiredLearningService>();

        if (await requiredLearning.FindByIdAsync(idOrName, cancellationToken) is { } rule)
        {
            return rule;
        }

        var named = (await requiredLearning.ListAsync(cancellationToken))
            .Where(candidate => string.Equals(candidate.Name, idOrName, StringComparison.OrdinalIgnoreCase))
            .ToArray();

        return named.Length == 1 ? named[0] : null;
    }

    /// <summary>
    /// Finds a person's assignment from the "assignmentId" argument, or from the "requirementId" and "person" arguments.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="services">The services.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The assignment, or the refusal to give.</returns>
    protected static async Task<(RequiredLearningAssignment Assignment, string Refusal)> FindAssignmentAsync(AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        var requiredLearning = services.GetRequiredService<IRequiredLearningService>();

        if (Read(arguments, "assignmentId") is { } assignmentId)
        {
            var assignment = await requiredLearning.FindAssignmentAsync(assignmentId, cancellationToken);

            return assignment is null
                ? (null, $"Nothing was changed: no person under a rule has the assignment id '{assignmentId}'.")
                : (assignment, null);
        }

        var rule = await FindRequirementAsync(services, Read(arguments, "requirementId"), cancellationToken);

        if (rule is null)
        {
            return (null, "Nothing was changed: give the assignmentId, or the requirementId (a rule's id or name) and the person.");
        }

        var person = Read(arguments, "person");
        var found = await FindPersonAsync(services, person, cancellationToken);

        if (found is null)
        {
            return (null, $"Nothing was changed: no single person has the user name, e-mail or id '{person}'.");
        }

        var match = (await requiredLearning.ListForUsersAsync([found.UserId], cancellationToken))
            .FirstOrDefault(candidate => candidate.RequirementId == rule.ItemId && candidate.UserId == found.UserId);

        return match is null
            ? (null, $"Nothing was changed: the rule '{rule.Name}' does not cover {found.UserName}.")
            : (match, null);
    }
}
