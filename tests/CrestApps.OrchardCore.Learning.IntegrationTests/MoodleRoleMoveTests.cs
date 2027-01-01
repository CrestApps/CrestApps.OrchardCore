using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tests.Learning.Moodle.Moves;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;
using OrchardCore.Users;
using YesSql;

namespace CrestApps.OrchardCore.Learning.IntegrationTests;

/// <summary>
/// The roles of a Moodle site moved to a running site: each level of Moodle with each kind of role.
/// </summary>
public sealed class MoodleRoleMoveTests
{
    private const string Site = "10";
    private const string Category = "40";
    private const string Course = "50";
    private const string Activity = "70";

    private static readonly Dictionary<string, string> _answers = new(StringComparer.Ordinal)
    {
        ["role:10:manager"] = "role:Training manager",
        ["role:10:helpdesk"] = "none",
        ["role:40:editingteacher"] = "Instructor",
        ["role:50:editingteacher"] = "Instructor",
        ["role:50:teacher"] = "Grader",
        ["staff:instructors"] = "role:Instructor",
        ["staff:graders"] = "none",
        ["admin:5"] = "yes",
    };

    [Fact]
    public async Task EachLevelWithEachRole_BecomesWhatWasChosenAndNothingMore()
    {
        // Arrange
        await using var site = await MoodleMoveSite.StartAsync("moodle-roles");
        var source = CreateSource();
        await AddRolesAsync(site);
        await site.RunAsync(services => MoodleCarrying.CarryAsync(services, MoodleTables.Users, source));
        var courses = await AddCoursesAsync(site, source, "20", "21", "22");

        // Act
        var dry = await CarryAsync(site, source, isDryRun: true);
        var first = await CarryAsync(site, source);
        var second = await CarryAsync(site, source);

        // Assert
        Assert.Equal(
            [
                "1:Created",
                "2:NotCarried:ChosenNot",
                "3:Created",
                "4:Created",
                "5:Matched",
                "6:Created",
                "7:NotCarried:Unanswered",
                "8:Matched:LearnerRole",
                "9:NotCarried:RoleLevel",
                "10:NotCarried:NoCourses",
                "11:NotCarried:PersonNotBrought",
                "12:NotCarried:ParentNotBrought",
                "13:Created",
            ],
            first);
        Assert.Equal(first, dry);
        Assert.DoesNotContain(second, outcome => outcome.Contains("Created", StringComparison.Ordinal));

        // The teacher of the category teaches the two courses below it, and not the third.
        Assert.Equal(["ann:Instructor"], await GetStaffAsync(site, courses["20"]));
        Assert.Equal(["ann:Instructor", "bob:Grader"], await GetStaffAsync(site, courses["21"]));
        Assert.Equal(["cid:Instructor"], await GetStaffAsync(site, courses["22"]));

        Assert.Equal(["Training manager"], await GetRolesAsync(site, "mia"));
        Assert.Equal(["Instructor"], await GetRolesAsync(site, "ann"));
        Assert.Equal(["Administrator"], await GetRolesAsync(site, "eva"));
        Assert.Empty(await GetRolesAsync(site, "bob"));
        Assert.Empty(await GetRolesAsync(site, "lee"));

        // Nobody can change a course they could not teach before. The staff has its rights once the course is published.
        foreach (var courseId in courses.Values)
        {
            await site.RunAsync(async services =>
            {
                var contents = services.GetRequiredService<IContentManager>();
                await contents.PublishAsync(await contents.GetAsync(courseId, VersionOptions.Latest));

                return true;
            });
        }

        foreach (var (person, allowed) in new[] { ("ann", new[] { "20", "21" }), ("bob", []), ("cid", ["22"]), ("mia", []), ("lee", []) })
        {
            Assert.Equal(allowed, await GetEditableAsync(site, person, courses));
        }
    }

    [Fact]
    public async Task WhoMayNotGiveARole_CannotGiveItWithAMove()
    {
        // Arrange: somebody who may run moves, and may not assign roles.
        await using var site = await MoodleMoveSite.StartAsync("moodle-role-rights");
        var source = CreateSource();
        await AddRolesAsync(site);
        await site.RunAsync(services => MoodleCarrying.CarryAsync(services, MoodleTables.Users, source));
        var moverId = await site.RunAsync(async services =>
        {
            var users = services.GetRequiredService<UserManager<IUser>>();

            return await users.GetUserIdAsync(await users.FindByNameAsync("bob"));
        });

        // Act
        var outcomes = await CarryAsync(site, source, userId: moverId, only: ["1", "13"]);

        // Assert
        Assert.Equal(["1:NotCarried:RoleNotAllowed", "13:NotCarried:RoleNotAllowed"], outcomes);
        Assert.Empty(await GetRolesAsync(site, "mia"));
        Assert.Empty(await GetRolesAsync(site, "eva"));
    }

    [Fact]
    public async Task WhatAPersonTookAwayHere_StaysAway_AndAnotherAnswerReplacesTheRole()
    {
        // Arrange
        await using var site = await MoodleMoveSite.StartAsync("moodle-role-again");
        var source = CreateSource();
        await AddRolesAsync(site);
        await site.RunAsync(services => MoodleCarrying.CarryAsync(services, MoodleTables.Users, source));
        var courses = await AddCoursesAsync(site, source, "22");
        await CarryAsync(site, source, only: ["1", "6"]);

        // Act: the answers change, then somebody takes the new role away.
        var answers = new Dictionary<string, string>(_answers) { ["role:10:manager"] = "role:Instructor", ["role:50:editingteacher"] = "Observer" };
        var changed = await CarryAsync(site, source, answers, only: ["1", "6"]);
        var roles = await GetRolesAsync(site, "mia");
        var staff = await GetStaffAsync(site, courses["22"]);
        await site.RunAsync(async services =>
        {
            var users = services.GetRequiredService<UserManager<IUser>>();

            return await users.RemoveFromRoleAsync(await users.FindByNameAsync("mia"), "Instructor");
        });
        var again = await CarryAsync(site, source, answers, only: ["1", "6"]);

        // Assert
        Assert.Equal(["1:Updated", "6:Updated"], changed);
        Assert.Equal(["Instructor"], roles);
        Assert.Equal(["cid:Observer"], staff);
        Assert.Equal(["1:Conflict:DeletedHere", "6:Unchanged"], again);
        Assert.Empty(await GetRolesAsync(site, "mia"));
    }

    private static StubRecordSource CreateSource()
    {
        var source = new StubRecordSource()
            .Add(MoodleTables.Roles, "1", ("shortname", "manager"), ("archetype", "manager"))
            .Add(MoodleTables.Roles, "3", ("shortname", "editingteacher"), ("archetype", "editingteacher"))
            .Add(MoodleTables.Roles, "4", ("shortname", "teacher"), ("archetype", "teacher"))
            .Add(MoodleTables.Roles, "5", ("shortname", "student"), ("archetype", "student"))
            .Add(MoodleTables.Roles, "9", ("shortname", "helpdesk"), ("archetype", ""))
            .Add(MoodleTables.CourseCategories, "2", ("name", "Office"), ("parent", "0"))
            .Add(MoodleTables.CourseCategories, "4", ("name", "Vehicles"), ("parent", "2"))
            .Add(MoodleTables.CourseCategories, "6", ("name", "Empty"), ("parent", "0"))
            .Add(MoodleTables.Courses, "20", ("fullname", "Typing"), ("category", "2"))
            .Add(MoodleTables.Courses, "21", ("fullname", "Vans"), ("category", "4"))
            .Add(MoodleTables.Courses, "22", ("fullname", "Other"), ("category", "9"));

        foreach (var (id, name) in new[] { ("1", "mia"), ("2", "ann"), ("3", "bob"), ("4", "cid"), ("5", "eva"), ("6", "lee") })
        {
            source.AddPerson(id, name, name + "@lab.test");
        }

        return source
            .Assign("1", "1", "1", Site, "0")
            .Assign("2", "9", "3", Site, "0")
            .Assign("3", "3", "2", Category, "2")
            .Assign("4", "4", "3", Course, "21")
            .Assign("5", "3", "2", Course, "21")
            .Assign("6", "3", "4", Course, "22")
            .Assign("7", "9", "3", Course, "22")
            .Assign("8", "5", "6", Course, "22")
            .Assign("9", "4", "6", Activity, "1")
            .Assign("10", "3", "2", Category, "6")
            .Assign("11", "3", "99", Course, "22")
            .Assign("12", "3", "2", Course, "77")
            .Assign("13", "1", "5", Site, "0");
    }

    private static Task<IReadOnlyList<string>> CarryAsync(MoodleMoveSite site, StubRecordSource source, Dictionary<string, string> answers = null, bool isDryRun = false, string userId = null, IEnumerable<string> only = null)
        => site.RunAsync(services => MoodleCarrying.CarryAsync(services, MoodleTables.RoleAssignments, source, answers ?? _answers, isDryRun, only, userId ?? site.AdminId));

    private static Task<bool> AddRolesAsync(MoodleMoveSite site)
        => site.RunAsync(async services =>
        {
            var roles = services.GetRequiredService<RoleManager<IRole>>();

            await roles.CreateAsync(new Role { RoleName = "Training manager" });
            await roles.CreateAsync(new Role
            {
                RoleName = "Instructor",
                RoleClaims = [new RoleClaim { ClaimType = Permission.ClaimType, ClaimValue = LearningPermissions.ManageOwnCourses.Name }],
            });

            return true;
        });

    // The courses as a run leaves them: drafts the ledger knows.
    private static Task<Dictionary<string, string>> AddCoursesAsync(MoodleMoveSite site, StubRecordSource source, params string[] ids)
        => site.RunAsync(async services =>
        {
            var contents = services.GetRequiredService<IContentManager>();
            var courses = new Dictionary<string, string>(StringComparer.Ordinal);

            foreach (var id in ids)
            {
                var course = await contents.NewAsync(LearningConstants.ContentTypes.Course);
                course.DisplayText = "Course " + id;
                await contents.CreateAsync(course, VersionOptions.Draft);
                courses[id] = course.ContentItemId;
            }

            var run = new ImportRun { ItemId = "courses", SourceSystem = source.SiteKey };
            await services.GetRequiredService<IImportLedger>().RecordAsync(run, [.. courses.Select(course => new ImportLedgerResult
            {
                Key = new ExternalRecordKey(source.SiteKey, MoodleTables.Courses, course.Key),
                Target = new RecordRef(RecordKinds.ContentItem, course.Value),
                Outcome = ImportOutcome.Created,
            })]);
            await services.GetRequiredService<ISession>().SaveChangesAsync();

            return courses;
        });

    private static Task<List<string>> GetStaffAsync(MoodleMoveSite site, string courseId)
        => site.RunAsync(async services =>
        {
            var users = services.GetRequiredService<UserManager<IUser>>();
            var course = await services.GetRequiredService<IContentManager>().GetAsync(courseId, VersionOptions.Latest);
            var staff = new List<string>();

            foreach (var member in course.Get<CoursePart>(nameof(CoursePart)).Staff)
            {
                staff.Add($"{(await users.FindByIdAsync(member.UserId)).UserName}:{member.Role}");
            }

            return staff.Order(StringComparer.Ordinal).ToList();
        });

    private static Task<IList<string>> GetRolesAsync(MoodleMoveSite site, string userName)
        => site.RunAsync(async services =>
        {
            var users = services.GetRequiredService<UserManager<IUser>>();

            return await users.GetRolesAsync(await users.FindByNameAsync(userName));
        });

    private static Task<List<string>> GetEditableAsync(MoodleMoveSite site, string userName, Dictionary<string, string> courses)
        => site.RunAsync(async services =>
        {
            var user = await services.GetRequiredService<UserManager<IUser>>().FindByNameAsync(userName);
            var principal = await services.GetRequiredService<IUserClaimsPrincipalFactory<IUser>>().CreateAsync(user);
            var authorization = services.GetRequiredService<IAuthorizationService>();
            var editable = new List<string>();

            foreach (var (id, courseId) in courses)
            {
                if (await authorization.AuthorizeAsync(principal, CommonPermissions.EditContent, await services.GetRequiredService<IContentManager>().GetAsync(courseId, VersionOptions.Latest)))
                {
                    editable.Add(id);
                }
            }

            return editable;
        });
}
