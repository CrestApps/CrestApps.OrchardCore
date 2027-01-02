using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Calls;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Staff.Core.Services;
using CrestApps.OrchardCore.Users;
using CrestApps.OrchardCore.Users.Core.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Learning.AI;

/// <summary>
/// Says who is enrolled in which course, or whose enrollment changes, before a person approves it.
/// </summary>
internal sealed class EnrollmentCallDescriber : IAIToolCallDescriber
{
    private readonly LearningAIRecords _records;
    private readonly EnrollmentListService _enrollments;
    private readonly PersonLookup _people;
    private readonly IContentManager _contentManager;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="EnrollmentCallDescriber"/> class.
    /// </summary>
    /// <param name="records">The learning records.</param>
    /// <param name="enrollments">The enrollments the user may manage.</param>
    /// <param name="people">Finds people by name.</param>
    /// <param name="contentManager">The content manager.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public EnrollmentCallDescriber(
        LearningAIRecords records,
        EnrollmentListService enrollments,
        PersonLookup people,
        IContentManager contentManager,
        IStringLocalizer<EnrollmentCallDescriber> stringLocalizer)
    {
        _records = records;
        _enrollments = enrollments;
        _people = people;
        _contentManager = contentManager;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async ValueTask<string> DescribeAsync(string toolName, AIFunctionArguments arguments, CancellationToken cancellationToken)
        => toolName == EnrollLearnersTool.TheName
            ? await DescribeEnrollAsync(arguments, cancellationToken)
            : await DescribeStatusAsync(arguments, cancellationToken);

    private async Task<string> DescribeEnrollAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var caller = AIToolCallerPrincipal.GetSignedIn(arguments.Services);

        if (AIModuleTools.ReadString(arguments, "course") is not { } reference || !AIModuleTools.TryReadStrings(arguments, "people", out var people))
        {
            return null;
        }

        // Only among the courses the user may enroll people in.
        var (course, _) = await _records.FindCourseAsync(reference, await _enrollments.GetEnrollableCourseIdsAsync(caller), cancellationToken);

        if (course is null)
        {
            return S["This will be refused: you can't enroll people in the course '{0}', or more than one has that name.", reference];
        }

        var names = new List<string>();

        foreach (var text in people)
        {
            if ((await _people.FindPersonAsync(text, caller, cancellationToken)).Person is { } person)
            {
                names.Add(NameOf(person));
            }
        }

        var team = AIModuleTools.ReadString(arguments, "team");

        return (names.Count, team) switch
        {
            (0, null) => S["This will be refused: none of the people to enroll in '{0}' was found.", course.DisplayText],
            (0, _) => S["Enroll the team '{0}' in '{1}'. They are told.", team, course.DisplayText],
            (_, null) => S.Plural(names.Count, "Enroll 1 person in '{1}': {2}. They are told.", "Enroll {0} people in '{1}': {2}. They are told.", course.DisplayText, AIToolCallText.Names(names)).Value,
            _ => S.Plural(names.Count, "Enroll the team '{3}' and 1 more person in '{1}': {2}. They are told.", "Enroll the team '{3}' and {0} more people in '{1}': {2}. They are told.", course.DisplayText, AIToolCallText.Names(names), team).Value,
        };
    }

    private async Task<string> DescribeStatusAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var number = AIModuleTools.ReadString(arguments, "enrollment");

        // The access rule let the user manage this enrollment.
        if (await _records.FindEnrollmentAsync(number, cancellationToken) is not { } enrollment)
        {
            return S["This will be refused: no enrollment has the number or id '{0}'.", number];
        }

        var course = (await _contentManager.GetAsync(enrollment.CourseId))?.DisplayText ?? enrollment.CourseId;
        var learner = await NameOfAsync(arguments.Services, enrollment.UserId, cancellationToken);

        if (!Enum.TryParse<EnrollmentStatus>(AIModuleTools.ReadString(arguments, "status"), ignoreCase: true, out var status))
        {
            return null;
        }

        return (enrollment.Status, status) switch
        {
            (EnrollmentStatus.Pending, EnrollmentStatus.Active) => S["Approve the request of {0} to take '{1}'. They are told.", learner, course],
            (EnrollmentStatus.Pending, EnrollmentStatus.Withdrawn) => S["Decline the request of {0} to take '{1}'. They are told.", learner, course],
            (_, EnrollmentStatus.Active) => S["Open '{1}' to {0} again.", learner, course],
            (_, EnrollmentStatus.Suspended) => S["Suspend {0} from '{1}'. They can't open the course until it is undone.", learner, course],
            (_, EnrollmentStatus.Withdrawn) => S["Withdraw {0} from '{1}'. They can't open the course any more.", learner, course],
            (_, EnrollmentStatus.Completed) => S["Mark '{1}' as completed for {0}, whatever they did in it.", learner, course],
            _ => null,
        };
    }

    private static async Task<string> NameOfAsync(IServiceProvider services, string userId, CancellationToken cancellationToken)
        => (await services.GetRequiredService<IUserSearchService>().GetAsync([userId], cancellationToken)) is [var user, ..] ? NameOf(user) : userId;

    private static string NameOf(UserSearchResult person)
        => string.IsNullOrWhiteSpace(person.DisplayName) ? person.UserName : person.DisplayName;
}
