using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Staff.Core.Services;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Teams.Services;
using CrestApps.OrchardCore.Users;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.AI;

/// <summary>
/// Enrolls people, or everyone in a team, in a course. Who is enrolled already is left as they are.
/// </summary>
internal sealed class EnrollLearnersTool : LearningAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "enrollLearners";

    private const int MaxPeople = 50;

    private static readonly JsonElement _schema = Schema($$"""
        {
          "type": "object",
          "properties": {
            "course": { "type": "string", "description": "The course's title or id." },
            "people": { "type": "array", "items": { "type": "string" }, "description": "The learners: user names, email addresses or names, or 'me' for the signed-in user." },
            "team": { "type": "string", "description": "Everyone in this team and the teams under it: its name or id." },
            "due": { "type": "string", "description": "When the course has to be completed: {{DeadlineFormats}}." },
            "accessEnds": { "type": "string", "description": "When the access to the course ends: {{DeadlineFormats}}. Left out, never." },
            "again": { "type": "boolean", "description": "true enrolls people who completed the course before once more. Left out, they are left out and named." },
            "ignorePrerequisites": { "type": "boolean", "description": "true enrolls people who don't meet the course's prerequisites. Only when the user says so." }
          },
          "required": ["course"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Enrolls people in a course, by name or a whole team at once (up to 50 people), with an optional due date and access end, and tells each of them. People who are enrolled already, or completed the course before, are left as they are and named in the answer. Training that is required of everyone in a group is a rule instead: see previewRequiredLearning.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc/>
    protected override string Refused => "Nobody was enrolled";

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var localClock = services.GetRequiredService<ILocalClock>();
        var (isValidDue, due) = await LocalTimeArguments.ReadDeadlineAsync(localClock, AIModuleTools.ReadString(arguments, "due"));
        var (isValidEnd, accessEnds) = await LocalTimeArguments.ReadDeadlineAsync(localClock, AIModuleTools.ReadString(arguments, "accessEnds"));

        if (!isValidDue || !isValidEnd)
        {
            return Refuse($"give due and accessEnds as {DeadlineFormats}.");
        }

        var now = services.GetRequiredService<IClock>().UtcNow;

        if (due < now || accessEnds < now)
        {
            return Refuse("the due date or the access end has passed already.");
        }

        if (!AIModuleTools.TryReadBool(arguments, "again", out var again) || !AIModuleTools.TryReadBool(arguments, "ignorePrerequisites", out var ignorePrerequisites))
        {
            return Refuse("again and ignorePrerequisites must be true or false.");
        }

        if (!AIModuleTools.TryReadStrings(arguments, "people", out var people))
        {
            return Refuse("people must be a list of user names, email addresses or names.");
        }

        if (AIModuleTools.ReadString(arguments, "course") is not { } reference)
        {
            return Refuse("give the course.");
        }

        var records = services.GetRequiredService<LearningAIRecords>();
        var visible = await services.GetRequiredService<EnrollmentListService>().GetEnrollableCourseIdsAsync(caller);
        var (course, problem) = await records.FindCourseAsync(reference, visible, cancellationToken);

        if (course is null)
        {
            return Refuse(problem);
        }

        var learners = new Dictionary<string, UserSearchResult>(StringComparer.Ordinal);
        var failed = new List<object>();

        foreach (var text in people)
        {
            var (person, unknown) = await services.GetRequiredService<PersonLookup>().FindPersonAsync(text, caller, cancellationToken);

            if (person is null)
            {
                failed.Add(new { person = text, reason = unknown });
            }
            else
            {
                learners[person.UserId] = person;
            }
        }

        if (AIModuleTools.ReadString(arguments, "team") is { } team && await AddTeamAsync(services, team, learners, failed, cancellationToken) is { } teamProblem)
        {
            return Refuse(teamProblem);
        }

        if (learners.Count == 0)
        {
            return failed.Count == 0
                ? Refuse("give the people or the team to enroll.")
                : AIModuleTools.Json(new { message = "Nobody was enrolled: none of the people was found.", failed });
        }

        if (learners.Count > MaxPeople)
        {
            return Refuse($"that is {learners.Count} people, and one call enrolls at most {MaxPeople}. For a large group, make the course required with a rule, or name part of the people.");
        }

        var request = new EnrollmentRequest
        {
            CourseId = course.ContentItemId,
            Source = LearningConstants.EnrollmentSources.Manual,
            SourceId = "Manual:" + UserIdOf(caller),
            AccessEndsUtc = accessEnds,
            DueUtc = due,
            IgnorePrerequisites = ignorePrerequisites == true,
            Actor = UserIdOf(caller),
        };

        return await EnrollAsync(services, course.DisplayText, request, learners.Values, again == true, failed, cancellationToken);
    }

    private static async Task<object> EnrollAsync(
        IServiceProvider services,
        string courseTitle,
        EnrollmentRequest request,
        IReadOnlyCollection<UserSearchResult> learners,
        bool again,
        List<object> failed,
        CancellationToken cancellationToken)
    {
        var localClock = services.GetRequiredService<ILocalClock>();
        var store = services.GetRequiredService<IEnrollmentStore>();
        var service = services.GetRequiredService<IEnrollmentService>();
        var enrolled = new List<object>();
        var skipped = new List<object>();

        foreach (var learner in learners.OrderBy(NameOf, StringComparer.CurrentCultureIgnoreCase))
        {
            if (!learner.IsEnabled)
            {
                skipped.Add(new { person = NameOf(learner), userName = learner.UserName, reason = "Their account is turned off." });

                continue;
            }

            var before = await store.ListByCourseForUserAsync(learner.UserId, request.CourseId, cancellationToken);

            if (before.FirstOrDefault(enrollment => enrollment.IsOpen) is { } open)
            {
                skipped.Add(new
                {
                    person = NameOf(learner),
                    userName = learner.UserName,
                    reason = open.Status == EnrollmentStatus.Pending
                        ? "They asked to be enrolled, and the request waits for approval. Approve it with setEnrollmentStatus."
                        : $"They are enrolled already ({open.Status}, {open.ProgressPercent}% done).",
                    enrollment = open.Number,
                    due = await AIModuleTools.ToLocalAsync(localClock, open.DueUtc),
                });

                continue;
            }

            if (!again && before.Where(enrollment => enrollment.Status == EnrollmentStatus.Completed).MaxBy(enrollment => enrollment.CompletedUtc) is { } completed)
            {
                skipped.Add(new
                {
                    person = NameOf(learner),
                    userName = learner.UserName,
                    reason = "They completed the course before.",
                    enrollment = completed.Number,
                    completed = await AIModuleTools.ToLocalAsync(localClock, completed.CompletedUtc),
                });

                continue;
            }

            request.UserId = learner.UserId;

            var result = await service.EnrollAsync(request, cancellationToken);

            if (!result.Succeeded)
            {
                failed.Add(new { person = NameOf(learner), userName = learner.UserName, reason = ErrorText(services, result.ErrorCode) });
            }
            else
            {
                enrolled.Add(new
                {
                    person = NameOf(learner),
                    userName = learner.UserName,
                    enrollment = result.Enrollment.Number,
                    due = await AIModuleTools.ToLocalAsync(localClock, result.Enrollment.DueUtc),
                });
            }
        }

        return AIModuleTools.Json(new
        {
            message = string.Concat(
                enrolled.Count switch
                {
                    0 => "Nobody was enrolled.",
                    1 => $"1 person was enrolled in '{courseTitle}'.",
                    _ => $"{enrolled.Count} people were enrolled in '{courseTitle}'.",
                },
                skipped.Count > 0 ? $" {skipped.Count} left as they are: tell the user who and why." : null,
                failed.Count > 0 ? $" {failed.Count} could not be enrolled: tell the user who and why." : null),
            course = courseTitle,
            courseId = request.CourseId,
            enrolled,
            skipped,
            failed = failed.Count > 0 ? failed : null,
        });
    }

    // Adds the people who are in a team, or a team under it, today. Returns why it can't, or null.
    private static async Task<string> AddTeamAsync(IServiceProvider services, string reference, Dictionary<string, UserSearchResult> learners, List<object> failed, CancellationToken cancellationToken)
    {
        if (services.GetService<ITeamManager>() is not { } teams || services.GetService<ITeamMembershipService>() is not { } memberships)
        {
            return "the feature 'Teams' is turned off. Name the people instead.";
        }

        var all = (await teams.ListTreeAsync(cancellationToken)).Select(entry => entry.Team).ToArray();
        var found = all.Where(team => team.ItemId == reference).ToArray();

        if (found.Length == 0)
        {
            found = [.. all.Where(team => string.Equals(team.Name, reference, StringComparison.OrdinalIgnoreCase))];
        }

        if (found.Length != 1)
        {
            return found.Length == 0
                ? $"no team has the name or id '{reference}'."
                : $"more than one team is called '{reference}'. Give the id of one: {string.Join(", ", found.Select(team => team.ItemId))}.";
        }

        var today = DateOnly.FromDateTime((await services.GetRequiredService<ILocalClock>().GetLocalNowAsync()).DateTime);
        var members = await memberships.GetMembersAsync(found[0].ItemId, includeSubTeams: true, today, cancellationToken);
        var userIds = members
            .Select(member => member.UserId)
            .Where(userId => !string.IsNullOrEmpty(userId) && !learners.ContainsKey(userId))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        foreach (var member in await services.GetRequiredService<PersonLookup>().GetPeopleAsync(userIds, cancellationToken))
        {
            learners[member.UserId] = member;
        }

        if (learners.Count == 0)
        {
            return $"nobody in the team '{found[0].Name}' has a user account.";
        }

        // Who can't sign in can't take a course: the user is told, so the team isn't taken for complete.
        var withoutAccount = members
            .Where(member => string.IsNullOrEmpty(member.UserId) && !string.IsNullOrEmpty(member.StaffMemberId))
            .Select(member => member.StaffMemberId)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if (withoutAccount.Length > 0)
        {
            var names = services.GetService<IStaffDirectory>() is { } staffDirectory
                ? await staffDirectory.GetNamesAsync(withoutAccount, cancellationToken)
                : new Dictionary<string, string>();

            failed.AddRange(withoutAccount.Select(id => new { person = names.GetValueOrDefault(id, id), reason = "They are in the team and have no user account." }));
        }

        return null;
    }

    private static string NameOf(UserSearchResult person)
        => string.IsNullOrWhiteSpace(person.DisplayName) ? person.UserName : person.DisplayName;
}
