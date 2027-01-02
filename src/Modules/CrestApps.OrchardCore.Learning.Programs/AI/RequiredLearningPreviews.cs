using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Learning.Programs.Models;
using CrestApps.OrchardCore.Learning.Programs.Services;
using CrestApps.OrchardCore.Users;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Programs.AI;

/// <summary>
/// What the preview and the run of a required-training rule share: what was shown, and the token that lets only that be
/// done.
/// </summary>
internal static class RequiredLearningPreviews
{
    /// <summary>
    /// What a token is for.
    /// </summary>
    public const string Purpose = "runRequiredLearning";

    private const int MaxShown = 50;

    /// <summary>
    /// Whether a run would change nothing that people notice.
    /// </summary>
    /// <param name="preview">The preview.</param>
    /// <returns><see langword="true"/> when nobody is added, released, enrolled or told.</returns>
    public static bool IsEmpty(RequiredLearningRunPreview preview)
        => preview.Required.Count == 0 && preview.Released.Count == 0 && preview.ToStart.Count == 0 && preview.ToTell.Count == 0;

    /// <summary>
    /// Gets a value that changes when the run would do something else than was shown.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <param name="preview">The preview.</param>
    /// <returns>The fingerprint.</returns>
    public static string Fingerprint(LearningRequirement rule, RequiredLearningRunPreview preview)
        => AIActionPreviews.Fingerprint(new
        {
            rule.ItemId,
            rule.TargetKind,
            rule.TargetId,
            preview.Covered,
            Required = preview.Required.OrderBy(person => person.UserId, StringComparer.Ordinal),
            Released = preview.Released.Order(StringComparer.Ordinal),
            ToStart = preview.ToStart.OrderBy(person => person.UserId, StringComparer.Ordinal),
            ToTell = preview.ToTell.OrderBy(person => person.UserId, StringComparer.Ordinal),
        });

    /// <summary>
    /// Describes what a run would do.
    /// </summary>
    /// <param name="services">The services of the call.</param>
    /// <param name="rule">The rule.</param>
    /// <param name="preview">The preview.</param>
    /// <param name="token">The token the run needs.</param>
    /// <param name="expiresAt">When it expires.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The description.</returns>
    public static async Task<object> DescribeAsync(
        IServiceProvider services,
        LearningRequirement rule,
        RequiredLearningRunPreview preview,
        string token,
        string expiresAt,
        CancellationToken cancellationToken)
    {
        var people = await RequiredLearningAIRecords.GetPeopleAsync(services, preview.Required.Concat(preview.ToStart).Concat(preview.ToTell).Select(person => person.UserId).Concat(preview.Released), cancellationToken);
        var toEnroll = preview.Required.Count(person => person.Standing == RequiredLearningRunStanding.ToStart) + preview.ToStart.Count;

        return new
        {
            rule = rule.Name,
            ruleId = rule.ItemId,
            training = await services.GetRequiredService<RequiredLearningRules>().GetTargetNameAsync(rule, cancellationToken),
            peopleCovered = preview.Covered,
            newlyRequiredCount = preview.Required.Count,
            newlyRequired = await PeopleAsync(services, people, preview.Required),
            noLongerRequiredCount = preview.Released.Count,
            noLongerRequired = preview.Released.Take(MaxShown).Select(userId => RequiredLearningAIRecords.NameOf(people, userId)),
            requiredBeforeNotEnrolledCount = preview.ToStart.Count,
            requiredBeforeNotEnrolled = await PeopleAsync(services, people, preview.ToStart),
            requiredBeforeNotToldCount = preview.ToTell.Count,
            requiredBeforeNotTold = await PeopleAsync(services, people, preview.ToTell),
            message = IsEmpty(preview)
                ? "Running the rule now would change nothing: everyone it covers has the training already. There is no need to run it."
                : $"Running the rule tries to enroll {toEnroll} people and tells each newly required person who hasn't completed it, and those an earlier run didn't tell. Show the user who is affected before running it.",
            previewToken = token,
            previewTokenExpires = expiresAt,
        };
    }

    private static async Task<List<object>> PeopleAsync(IServiceProvider services, IReadOnlyDictionary<string, UserSearchResult> people, IReadOnlyList<RequiredLearningRunPerson> shown)
    {
        var localClock = services.GetRequiredService<ILocalClock>();
        var described = new List<object>();

        foreach (var person in shown.Take(MaxShown))
        {
            described.Add(new
            {
                person = RequiredLearningAIRecords.NameOf(people, person.UserId),
                due = await AIModuleTools.ToLocalAsync(localClock, person.DueUtc),
                what = person.Standing switch
                {
                    RequiredLearningRunStanding.ToStart => "is enrolled and told",
                    RequiredLearningRunStanding.Assigned => "is enrolled already and is told that it is required",
                    _ => "completed it before, so is only marked completed",
                },
            });
        }

        return described;
    }
}
