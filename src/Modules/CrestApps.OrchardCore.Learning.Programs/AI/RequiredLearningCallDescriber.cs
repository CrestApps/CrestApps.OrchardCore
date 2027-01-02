using CrestApps.OrchardCore.AI.Calls;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Learning.Programs.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Learning.Programs.AI;

/// <summary>
/// Says how many people a run of a required-learning rule enrolls and tells, before a person approves it.
/// </summary>
internal sealed class RequiredLearningCallDescriber : IAIToolCallDescriber
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="RequiredLearningCallDescriber"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public RequiredLearningCallDescriber(
        IStringLocalizer<RequiredLearningCallDescriber> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async ValueTask<string> DescribeAsync(string toolName, AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        // In a scope of its own, as the tool's preview: what is worked out here is saved nowhere.
        await using var scope = arguments.Services.CreateAsyncScope();

        var (rule, _) = await RequiredLearningAIRecords.FindRuleAsync(scope.ServiceProvider, AIModuleTools.ReadString(arguments, "rule"), cancellationToken);

        if (rule is null)
        {
            return S["This will be refused: the rule was not found."];
        }

        var preview = await scope.ServiceProvider.GetRequiredService<IRequiredLearningService>().PreviewRunAsync(rule.ItemId, cancellationToken);

        if (preview.Problem is not null || RequiredLearningPreviews.IsEmpty(preview))
        {
            return S["This will be refused: running the rule '{0}' would change nothing now.", rule.Name];
        }

        var told = preview.Required.Concat(preview.ToStart).Concat(preview.ToTell).Select(person => person.UserId).Distinct(StringComparer.Ordinal).ToArray();
        var people = await RequiredLearningAIRecords.GetPeopleAsync(scope.ServiceProvider, told.Concat(preview.Released), cancellationToken);
        var released = preview.Released.Count == 0
            ? null
            : " " + S.Plural(preview.Released.Count, "1 person no longer has to take it.", "{0} people no longer have to take it.").Value;

        return told.Length == 0
            ? S["Run the required-learning rule '{0}'.", rule.Name].Value + released
            : S.Plural(told.Length, "Run the required-learning rule '{1}': 1 person is enrolled or told that they have to take it: {2}.", "Run the required-learning rule '{1}': {0} people are enrolled or told that they have to take it: {2}.", rule.Name, AIToolCallText.Names(told.Select(userId => RequiredLearningAIRecords.NameOf(people, userId)))).Value + released;
    }
}
