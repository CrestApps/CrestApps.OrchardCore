using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Moves.People;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Roles;

/// <summary>
/// Asks what the roles of Moodle become.
/// </summary>
internal sealed class MoodleRoleSection : IMoodleMappingSection
{
    // More people than this hold a role on the whole site only where somebody gave it to everybody.
    private const int MaximumAdministrators = 50;

    private readonly MoodleSiteRoles _siteRoles;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleRoleSection"/> class.
    /// </summary>
    /// <param name="siteRoles">The roles of the site.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public MoodleRoleSection(MoodleSiteRoles siteRoles, IStringLocalizer<MoodleRoleSection> stringLocalizer)
    {
        _siteRoles = siteRoles;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public string Name => "roles";

    /// <inheritdoc />
    [JsonIgnore]
    public LocalizationSource Title => LocalizationSource.Create<MoodleRoleSection>("Roles");

    /// <inheritdoc />
    public LocalizedString Description
        => S["Learners need no role: their enrollments come along. Say here what becomes of the people who teach and manage."];

    /// <inheritdoc />
    public int Order => 400;

    /// <inheritdoc />
    public async Task<IReadOnlyList<MoodleMappingQuestion>> GetQuestionsAsync(IMoodleRecordSource source, CancellationToken cancellationToken = default)
    {
        var roles = await MoodleRoles.GetAsync(source);
        var counts = new SortedDictionary<(string Level, string Role), int>();
        var managers = new HashSet<string>(StringComparer.Ordinal);

        await foreach (var assignment in source.ReadAsync(MoodleTables.RoleAssignments, cancellationToken))
        {
            var level = assignment.Get("contextlevel");

            if (roles.Find(assignment.Get("roleid")) is not { } role ||
                level is not (MoodleContextLevels.Site or MoodleContextLevels.Category or MoodleContextLevels.Course) ||
                (level != MoodleContextLevels.Site && MoodleRoles.IsLearner(role)))
            {
                continue;
            }

            counts[(level, role.Id)] = counts.GetValueOrDefault((level, role.Id)) + 1;

            if (level == MoodleContextLevels.Site)
            {
                managers.Add(assignment.Get("userid"));
            }
        }

        if (counts.Count == 0)
        {
            return [];
        }

        var siteRoles = await _siteRoles.ListAsync(cancellationToken);
        var questions = counts.Select(pair => Ask(pair.Key.Level, roles.Find(pair.Key.Role), pair.Value, siteRoles)).ToList();

        if (counts.Keys.Any(key => key.Level != MoodleContextLevels.Site))
        {
            questions.Add(AskStaffRole(MoodleRoleAnswers.InstructorRole, S["Role of instructors and assistants on this site"], LearningConstants.CourseStaffRoles.Instructor, siteRoles));
            questions.Add(AskStaffRole(MoodleRoleAnswers.GraderRole, S["Role of graders and observers on this site"], LearningConstants.CourseStaffRoles.Grader, siteRoles));
        }

        await AddAdministratorsAsync(questions, source, managers);

        return questions;
    }

    private MoodleMappingQuestion Ask(string level, MoodleRecord role, int count, IReadOnlyList<(string Name, bool IsCritical)> siteRoles)
    {
        var name = GetName(role);

        return new MoodleMappingQuestion(
            MoodleRoleAnswers.ForRole(level, role.Get("shortname")),
            level switch
            {
                MoodleContextLevels.Site => S["'{0}' on the whole site", name],
                MoodleContextLevels.Category => S["'{0}' in a course category", name],
                _ => S["'{0}' in a course", name],
            })
        {
            Detail = level == MoodleContextLevels.Category ? S["The role is given in every course below the category, and the report lists each of them."] : null,
            Count = count,
            Options = level == MoodleContextLevels.Site ? GetSiteRoleOptions(siteRoles) : GetStaffOptions(),
            Suggestion = Suggest(level, role.Get("archetype")),
        };
    }

    // A role somebody made up has no suggestion, so a person has to look at it.
    private static string Suggest(string level, string archetype)
        => (level, archetype) switch
        {
            (_, null or "") => null,
            (MoodleContextLevels.Site, _) => MoodleRoleAnswers.None,
            (_, "editingteacher" or "manager") => LearningConstants.CourseStaffRoles.Instructor,
            (_, "teacher") => LearningConstants.CourseStaffRoles.Grader,
            _ => MoodleRoleAnswers.None,
        };

    private List<MoodleMappingOption> GetStaffOptions()
        =>
        [
            new(MoodleRoleAnswers.None, S["Nothing"]),
            new(LearningConstants.CourseStaffRoles.Instructor, S["Instructor: teaches and changes the course"]),
            new(LearningConstants.CourseStaffRoles.Assistant, S["Assistant: helps the instructor and changes the course"]),
            new(LearningConstants.CourseStaffRoles.Grader, S["Grader: grades work in the course"]),
            new(LearningConstants.CourseStaffRoles.Observer, S["Observer: sees the records of the learners"]),
        ];

    private List<MoodleMappingOption> GetSiteRoleOptions(IReadOnlyList<(string Name, bool IsCritical)> siteRoles)
        =>
        [
            new(MoodleRoleAnswers.None, S["Nothing"]),
            .. siteRoles.Select(role => new MoodleMappingOption(
                MoodleRoleAnswers.RolePrefix + role.Name,
                role.Name,
                role.IsCritical ? S["The role '{0}' can change users, roles or settings of this site. Everybody with the role in Moodle gets it.", role.Name] : null)),
        ];

    private MoodleMappingQuestion AskStaffRole(string key, string title, string suggestion, IReadOnlyList<(string Name, bool IsCritical)> siteRoles)
        => new(key, title)
        {
            Detail = S["On the staff of a course a person can do only what a role with the permission 'Manage own courses' lets them. Without one they open no course in the admin."],
            Options = GetSiteRoleOptions(siteRoles),
            Suggestion = siteRoles.Any(role => role.Name == suggestion && !role.IsCritical) ? MoodleRoleAnswers.RolePrefix + suggestion : MoodleRoleAnswers.None,
        };

    // Nobody becomes an administrator by a rule: it is asked for each person.
    private async Task AddAdministratorsAsync(List<MoodleMappingQuestion> questions, IMoodleRecordSource source, HashSet<string> managers)
    {
        if (managers.Count is 0 or > MaximumAdministrators)
        {
            return;
        }

        var people = await MoodlePeople.GetAsync(source);

        foreach (var person in people.All.Where(person => managers.Contains(person.Id) && person.IsUsable))
        {
            questions.Add(new MoodleMappingQuestion(MoodleRoleAnswers.ForAdministrator(person.Id), S["Make {0} {1} an administrator here", person.Record.Get("firstname"), person.Record.Get("lastname")])
            {
                Detail = S["They have a role on the whole site in Moodle."],
                Options =
                [
                    new MoodleMappingOption(MoodleRoleAnswers.None, S["No"]),
                    new MoodleMappingOption(MoodleRoleAnswers.Yes, S["Yes"], S["An administrator can do everything on this site."]),
                ],
                Suggestion = MoodleRoleAnswers.None,
            });
        }
    }

    // The roles Moodle comes with have no name of their own in a backup.
    private string GetName(MoodleRecord role)
        => !string.IsNullOrWhiteSpace(role.Get("name"))
            ? role.Get("name").Trim()
            : role.Get("shortname") switch
            {
                "manager" => S["Manager"],
                "coursecreator" => S["Course creator"],
                "editingteacher" => S["Teacher"],
                "teacher" => S["Non-editing teacher"],
                "student" => S["Student"],
                "guest" => S["Guest"],
                "user" => S["Authenticated user"],
                _ => role.Get("shortname"),
            };
}
