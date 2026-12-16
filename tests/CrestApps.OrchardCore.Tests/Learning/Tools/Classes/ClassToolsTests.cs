using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Learning;
using CrestApps.OrchardCore.Learning.Classes;
using CrestApps.OrchardCore.Learning.Classes.AITools;
using CrestApps.OrchardCore.Learning.Classes.Core.Services;
using CrestApps.OrchardCore.Learning.Classes.Models;
using CrestApps.OrchardCore.Learning.Classes.Services;
using CrestApps.OrchardCore.Learning.Core.AI;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Scheduling;
using CrestApps.OrchardCore.Scheduling.Core;
using CrestApps.OrchardCore.Scheduling.Core.Indexes;
using CrestApps.OrchardCore.Scheduling.Models;
using CrestApps.OrchardCore.Scheduling.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Learning.Assessments;
using CrestApps.OrchardCore.Tests.Scheduling;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Users;
using static CrestApps.OrchardCore.Tests.Learning.Tools.LearningToolTestKit;

namespace CrestApps.OrchardCore.Tests.Learning.Tools.Classes;

/// <summary>
/// The class tools act as the class session pages and the class panel do: staff only on classes they may manage, with the
/// session editor's checks, times in the user's time zone, and attendance that completes the class; learners only on
/// their own enrollment in the course of the class.
/// </summary>
public sealed class ClassToolsTests
{
    private static readonly string _manageClasses = LearningClassesPermissions.ManageLearningClasses.Name;
    private static readonly string _learner = LearningPermissions.AccessLearning.Name;

    internal static readonly (string Name, bool RequiresApproval, bool Staff, Func<AIFunction> Create)[] Tools =
    [
        (ListClassSessionsTool.TheName, false, true, () => new ListClassSessionsTool()),
        (GetClassSessionRosterTool.TheName, false, true, () => new GetClassSessionRosterTool()),
        (RecordClassAttendanceTool.TheName, false, true, () => new RecordClassAttendanceTool()),
        (SaveClassSessionTool.TheName, true, true, () => new SaveClassSessionTool()),
        (CancelClassSessionTool.TheName, true, true, () => new CancelClassSessionTool()),
        (ListMyClassSessionsTool.TheName, false, false, () => new ListMyClassSessionsTool()),
        (RegisterMeForClassSessionTool.TheName, false, false, () => new RegisterMeForClassSessionTool()),
        (AcceptMyClassPlaceTool.TheName, false, false, () => new AcceptMyClassPlaceTool()),
        (CancelMyClassRegistrationTool.TheName, false, false, () => new CancelMyClassRegistrationTool()),
    ];

    public static TheoryData<string> ToolNames
    {
        get
        {
            var data = new TheoryData<string>();

            foreach (var tool in Tools)
            {
                data.Add(tool.Name);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(ToolNames))]
    public async Task Tool_RefusesSomeoneWhoIsNotSignedIn_OrMayNotUseIt_AndChangesNothing(string toolName)
    {
        // Arrange
        var (h, session) = await CreateAsync();
        await using var _ = h;
        await EnrollAsync(h, "ana");
        var tool = Tools.Single(candidate => candidate.Name == toolName).Create();
        var arguments = new Dictionary<string, object>
        {
            ["classItemId"] = "class1",
            ["sessionId"] = session.ItemId,
            ["reason"] = "Trainer ill",
            ["capacity"] = 9,
            ["marks"] = new[] { new Dictionary<string, object> { ["person"] = "ana", ["attendance"] = "Attended" } },
        };

        // Act
        var anonymous = await InvokeAsync(h, tool, Anonymous, arguments);
        var nobody = await InvokeAsync(h, tool, User("ana"), arguments);
        var stored = await FindSessionAsync(h, session.ItemId);
        var registrations = await h.RunAsync(services => services.GetRequiredService<ISchedulingSessionService>().ListRegistrationsAsync(session.ItemId), commit: false);

        // Assert
        Assert.Equal(LearningToolBase.SignInRequired, anonymous);
        Assert.StartsWith("Nothing was", Assert.IsType<string>(nobody), StringComparison.Ordinal);
        Assert.Equal(SchedulingSessionStatus.Scheduled, stored.Status);
        Assert.Equal(5, stored.Capacity);
        Assert.Empty(registrations);
    }

    [Fact]
    public async Task ListClassSessions_ListsTheSessionsOfAClassOrACourse_InTheUsersTimeZone_OnlyForWhoMayManageIt()
    {
        // Arrange
        var (h, session) = await CreateAsync();
        await using var _ = h;
        var ana = await EnrollAsync(h, "ana");
        await RegisterAsync(h, ana, session);
        var admin = User("admin", _manageClasses);

        // Act
        var byClass = Parse(await InvokeAsync(h, new ListClassSessionsTool(), admin, new() { ["classItemId"] = "class1" }));
        var byCourse = Parse(await InvokeAsync(h, new ListClassSessionsTool(), admin, new() { ["courseId"] = "c1" }));
        var ownCoursesWithoutStaff = await InvokeAsync(h, new ListClassSessionsTool(), User("teacher", LearningPermissions.ManageOwnCourses.Name), new() { ["classItemId"] = "class1" });
        var notAClass = await InvokeAsync(h, new ListClassSessionsTool(), admin, new() { ["classItemId"] = "lesson" });

        // Assert
        var row = Assert.Single(Assert.Single(byClass.GetProperty("classes").EnumerateArray()).GetProperty("sessions").EnumerateArray());
        Assert.Equal(session.ItemId, row.GetProperty("sessionId").GetString());
        Assert.Equal(1, row.GetProperty("taken").GetInt32());
        Assert.Equal(4, row.GetProperty("placesLeft").GetInt32());
        Assert.Equal("2026-11-10 09:00", Assert.Single(row.GetProperty("meetings").EnumerateArray()).GetProperty("start").GetString());
        Assert.Equal(TimeZoneId, byClass.GetProperty("timeZone").GetString());
        Assert.Equal(3, byCourse.GetProperty("classes").GetArrayLength());
        Assert.StartsWith("Nothing was done: the user may not manage this class", Assert.IsType<string>(ownCoursesWithoutStaff), StringComparison.Ordinal);
        Assert.StartsWith("Nothing was listed", Assert.IsType<string>(notAClass), StringComparison.Ordinal);
    }

    [Fact]
    public async Task SaveClassSession_AddsASessionFromLocalTimes_ChangesOnlyWhatItIsGiven_AndKeepsTheEditorsChecks()
    {
        // Arrange
        var (h, session) = await CreateAsync();
        await using var _ = h;
        var admin = User("admin", _manageClasses);

        // Act
        var added = Parse(await InvokeAsync(h, new SaveClassSessionTool(), admin, new()
        {
            ["classItemId"] = "class2",
            ["title"] = "Evening practical",
            ["meetings"] = new[] { new Dictionary<string, object> { ["date"] = "2026-11-12", ["start"] = "18:00", ["end"] = "20:30" } },
            ["capacity"] = 8,
            ["meetingUrl"] = "https://meet.example.com/x",
            ["registrationCloses"] = "2026-11-11T17:00",
        }));
        var changed = Parse(await InvokeAsync(h, new SaveClassSessionTool(), admin, new() { ["sessionId"] = session.ItemId, ["capacity"] = 12 }));
        var badMeeting = await InvokeAsync(h, new SaveClassSessionTool(), admin, new()
        {
            ["sessionId"] = session.ItemId,
            ["meetings"] = new[] { new Dictionary<string, object> { ["date"] = "2026-11-12", ["start"] = "18:00", ["end"] = "17:00" } },
        });
        var badLink = await InvokeAsync(h, new SaveClassSessionTool(), admin, new() { ["sessionId"] = session.ItemId, ["meetingUrl"] = "meet.example.com" });
        var newId = added.GetProperty("session").GetProperty("sessionId").GetString();
        var stored = await FindSessionAsync(h, newId);
        var original = await FindSessionAsync(h, session.ItemId);

        // Assert
        Assert.Equal("The session was added.", added.GetProperty("message").GetString());
        Assert.Equal("Evening practical", stored.Title);
        Assert.Equal(8, stored.Capacity);
        Assert.Equal(ClassesConstants.SessionSource, stored.Source);
        Assert.Equal("class2", stored.SourceId);
        Assert.Equal(new DateTime(2026, 11, 12, 23, 0, 0, DateTimeKind.Utc), Assert.Single(stored.Meetings).StartUtc);
        Assert.Equal(new DateTime(2026, 11, 11, 22, 0, 0, DateTimeKind.Utc), stored.RegistrationClosesUtc);
        Assert.Equal(12, changed.GetProperty("session").GetProperty("capacity").GetInt32());
        Assert.Equal(12, original.Capacity);
        Assert.Equal(session.Meetings[0].StartUtc, Assert.Single(original.Meetings).StartUtc);
        Assert.StartsWith("Nothing was saved: Give meeting 1 a start and an end after it.", Assert.IsType<string>(badMeeting), StringComparison.Ordinal);
        Assert.StartsWith("Nothing was saved: Paste a full meeting link", Assert.IsType<string>(badLink), StringComparison.Ordinal);
    }

    [Fact]
    public async Task CancelClassSession_NeedsAReason_AndCancelsTheSessionWithItsRegistrations()
    {
        // Arrange
        var (h, session) = await CreateAsync();
        await using var _ = h;
        var ana = await EnrollAsync(h, "ana");
        await RegisterAsync(h, ana, session);
        var admin = User("admin", _manageClasses);

        // Act
        var noReason = await InvokeAsync(h, new CancelClassSessionTool(), admin, new() { ["sessionId"] = session.ItemId });
        var cancelled = Parse(await InvokeAsync(h, new CancelClassSessionTool(), admin, new() { ["sessionId"] = session.ItemId, ["reason"] = "The trainer is ill" }));
        var again = await InvokeAsync(h, new CancelClassSessionTool(), admin, new() { ["sessionId"] = session.ItemId, ["reason"] = "x" });
        var saveCancelled = await InvokeAsync(h, new SaveClassSessionTool(), admin, new() { ["sessionId"] = session.ItemId, ["capacity"] = 3 });
        var stored = await FindSessionAsync(h, session.ItemId);
        var registrations = await h.RunAsync(services => services.GetRequiredService<ISchedulingSessionService>().ListRegistrationsAsync(session.ItemId), commit: false);

        // Assert
        Assert.StartsWith("Nothing was done: say why", Assert.IsType<string>(noReason), StringComparison.Ordinal);
        Assert.Equal(1, cancelled.GetProperty("placesThatWereTaken").GetInt32());
        Assert.Equal(SchedulingSessionStatus.Cancelled, stored.Status);
        Assert.All(registrations, appointment => Assert.Equal(AppointmentStatus.Cancelled, appointment.Status));
        Assert.Equal("Nothing was done: the session is already cancelled.", again);
        Assert.Equal("Nothing was saved: a cancelled session cannot be changed.", saveCancelled);
    }

    [Fact]
    public async Task RosterAndAttendance_ShowWhoHasAPlace_AndMarkAttendanceByPerson_PartialNeedsMinutes()
    {
        // Arrange
        var (h, session) = await CreateAsync();
        await using var _ = h;
        var ana = await EnrollAsync(h, "ana");
        var ben = await EnrollAsync(h, "ben");
        var anaPlace = await RegisterAsync(h, ana, session);
        await RegisterAsync(h, ben, session);
        var admin = User("admin", _manageClasses);

        // Act
        var roster = Parse(await InvokeAsync(h, new GetClassSessionRosterTool(), admin, new() { ["sessionId"] = session.ItemId }));
        var marked = Parse(await InvokeAsync(h, new RecordClassAttendanceTool(), admin, new()
        {
            ["sessionId"] = session.ItemId,
            ["marks"] = new[]
            {
                new Dictionary<string, object> { ["person"] = "ana", ["attendance"] = "Attended" },
                new Dictionary<string, object> { ["person"] = "ben", ["attendance"] = "Partial" },
                new Dictionary<string, object> { ["person"] = "zed", ["attendance"] = "Attended" },
            },
        }));
        var appointments = await h.RunAsync(services => services.GetRequiredService<ISchedulingSessionService>().ListRegistrationsAsync(session.ItemId), commit: false);

        // Assert
        Assert.Equal(new[] { "ana", "ben" }, roster.GetProperty("registrations").EnumerateArray().Select(row => row.GetProperty("name").GetString()));
        Assert.True(roster.GetProperty("registrations")[0].GetProperty("canMark").GetBoolean());
        Assert.Equal(1, marked.GetProperty("changed").GetInt32());
        Assert.Equal(1, marked.GetProperty("partialWithoutMinutes").GetInt32());
        Assert.Equal("zed", Assert.Single(marked.GetProperty("notOnRoster").EnumerateArray()).GetString());
        Assert.Equal(AppointmentAttendance.Attended, appointments.Single(appointment => appointment.ItemId == anaPlace.Registration.Appointment.ItemId).Attendance);
        Assert.Equal(AppointmentAttendance.Unmarked, appointments.Single(appointment => appointment.UserId == "ben").Attendance);
    }

    [Fact]
    public async Task LearnerTools_RegisterWaitAcceptAndGiveUp_OnTheLearnersOwnEnrollmentOnly()
    {
        // Arrange
        var (h, session) = await CreateAsync(capacity: 1);
        await using var _ = h;
        await EnrollAsync(h, "ana");
        var ben = await EnrollAsync(h, "ben");
        var anaUser = User("ana", _learner);
        var benUser = User("ben", _learner);

        await InvokeAsync(h, new SaveClassSessionTool(), User("admin", _manageClasses), new() { ["sessionId"] = session.ItemId, ["meetingUrl"] = "https://meet.example.com/x" });

        // Act
        var before = Parse(await InvokeAsync(h, new ListMyClassSessionsTool(), anaUser, new() { ["classItemId"] = "class1" }));
        var anaRegistered = Parse(await InvokeAsync(h, new RegisterMeForClassSessionTool(), anaUser, new() { ["classItemId"] = "class1", ["sessionId"] = session.ItemId }));
        var benWaiting = Parse(await InvokeAsync(h, new RegisterMeForClassSessionTool(), benUser, new() { ["classItemId"] = "class1", ["sessionId"] = session.ItemId }));
        var benNoOffer = await InvokeAsync(h, new AcceptMyClassPlaceTool(), benUser, new() { ["classItemId"] = "class1" });
        var anaGaveUp = Parse(await InvokeAsync(h, new CancelMyClassRegistrationTool(), anaUser, new() { ["classItemId"] = "class1" }));
        var benOffered = Parse(await InvokeAsync(h, new ListMyClassSessionsTool(), benUser, new() { ["classItemId"] = "class1" }));
        var benAccepted = Parse(await InvokeAsync(h, new AcceptMyClassPlaceTool(), benUser, new() { ["classItemId"] = "class1" }));
        var cidNotEnrolled = await InvokeAsync(h, new RegisterMeForClassSessionTool(), User("cid", _learner), new() { ["classItemId"] = "class1", ["sessionId"] = session.ItemId });
        var cidList = await InvokeAsync(h, new ListMyClassSessionsTool(), User("cid", _learner), new() { ["courseId"] = "c1" });
        var benPlace = await h.RunAsync(services => services.GetRequiredService<IClassRegistrationService>().FindAsync(ben.ItemId, "class1"), commit: false);

        // Assert
        var listed = Assert.Single(Assert.Single(before.GetProperty("classes").EnumerateArray()).GetProperty("sessions").EnumerateArray());
        Assert.True(listed.GetProperty("canRegister").GetBoolean());
        Assert.Equal(1, listed.GetProperty("placesLeft").GetInt32());
        Assert.Equal("Open", listed.GetProperty("registration").GetString());
        Assert.Equal("You have a place in the session.", anaRegistered.GetProperty("message").GetString());
        Assert.Equal("Waiting", benWaiting.GetProperty("place").GetProperty("state").GetString());
        Assert.StartsWith("Nothing was done: You have no offered place", Assert.IsType<string>(benNoOffer), StringComparison.Ordinal);
        Assert.Equal("You gave up your place.", anaGaveUp.GetProperty("message").GetString());
        Assert.Equal("You accepted the place in the session.", benAccepted.GetProperty("message").GetString());

        // As on the class page, the meeting link shows once the place is confirmed, not while it waits or is offered.
        var offered = Assert.Single(benOffered.GetProperty("classes").EnumerateArray()).GetProperty("myPlace");
        Assert.Equal("Offered", offered.GetProperty("state").GetString());
        Assert.Null(MeetingUrl(offered));
        Assert.Null(MeetingUrl(benWaiting.GetProperty("place")));
        Assert.Equal("https://meet.example.com/x", MeetingUrl(anaRegistered.GetProperty("place")));
        Assert.Equal("https://meet.example.com/x", MeetingUrl(benAccepted.GetProperty("place")));
        Assert.Equal(AppointmentStatus.Confirmed, benPlace.Appointment.Status);
        Assert.Equal("Nothing was done: You are not enrolled in the course of this class.", cidNotEnrolled);
        Assert.StartsWith("Nothing was found", Assert.IsType<string>(cidList), StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(ToolNames))]
    public void Tool_IsRegisteredOnTheClassesFeature_WithItsTextsAndApproval(string toolName)
    {
        // Act
        var tools = GetTools(typeof(CrestApps.OrchardCore.Learning.Classes.AIToolsStartup));
        var (feature, required) = GetFeatures(typeof(CrestApps.OrchardCore.Learning.Classes.AIToolsStartup));
        var expected = Tools.Single(candidate => candidate.Name == toolName);

        // Assert
        Assert.True(tools.TryGetValue(toolName, out var tool), $"The tool '{toolName}' is not registered.");
        Assert.Equal(9, tools.Count);
        Assert.False(string.IsNullOrWhiteSpace(tool.Title));
        Assert.NotEqual(toolName, tool.Title);
        Assert.False(string.IsNullOrWhiteSpace(tool.Description));
        Assert.Equal("Learning", tool.Category);
        Assert.True(tool.IsSelectable());
        Assert.Equal(expected.RequiresApproval, tool.RequiresApproval);
        Assert.Equal(toolName, expected.Create().Name);
        Assert.Equal(ClassesConstants.Feature, feature);
        Assert.Contains(AIFeatureIds.Agent, required);
    }

    internal static async Task<(CalendarTestHarness Harness, SchedulingSession Session)> CreateAsync(int capacity = 5)
    {
        InMemoryCourses courseItems = null;
        var (harness, courses, _) = await LearningTestHarness.CreateAsync(
            services =>
            {
                services.AddSchedulingCore();
                services.AddLearningClassesCore();
                services.RemoveAll<IDistributedLock>();
                services.AddSingleton<IDistributedLock, CrestApps.OrchardCore.Tests.Workforce.TimeOffKit.KeyedLock>();
                services.RemoveAll<IClock>();
                services.AddSingleton<IClock>(new TestClock { UtcNow = CalendarTestHarness.Now });
                services.AddSingleton(Users());
                var people = AddToolServices(services);
                people.Set("ana", "ana", "ana@example.com");
                people.Set("ben", "ben", "ben@example.com");
                people.Set("cid", "cid", "cid@example.com");
                services.AddSingleton<IContentManager>(provider =>
                {
                    courseItems = (InMemoryCourses)provider.GetRequiredService<ICourseStructureService>();
                    var content = new Mock<IContentManager>();
                    content
                        .Setup(manager => manager.GetAsync(It.IsAny<string>(), It.IsAny<VersionOptions>()))
                        .Returns<string, VersionOptions>((id, _) => Task.FromResult(Find(courseItems, id)));

                    return content.Object;
                });
                services.AddScoped<LearnerUserLookup>();
                services.AddScoped<ClassesAdminScope>();
                services.AddScoped<ClassLearnerResolver>();
                services.AddScoped<ClassSessionAdmin>();
                services.AddScoped<ClassPanelBuilder>();
                services.AddScoped<ClassRegistrationText>();
            },
            async schemaBuilder =>
            {
                await SchedulingIndexSchema.CreateAsync(schemaBuilder);
                await SchedulingSessionIndexSchema.CreateAsync(schemaBuilder);
                await LeasedWorkItemIndexSchema.CreateAsync(schemaBuilder, ClassFollowUpWork.CollectionName);
            },
            [new SchedulingResourceIndexProvider(), new AppointmentTypeIndexProvider(), new AppointmentIndexProvider(), new WaitlistEntryIndexProvider(), .. SchedulingSessionIndexSchema.Providers(), new LeasedWorkItemIndexProvider<ClassFollowUpWork>(ClassFollowUpWork.CollectionName)],
            [SchedulingConstants.CollectionName, ClassFollowUpWork.CollectionName]);

        courses.AddCourse("c1");
        courses.AddItem("c1", "lesson");
        courses.AddItem("c1", "class1", kind: ClassesConstants.ClassKind, completionMode: CompletionModes.Attended).Apply(new ClassPart());
        courses.AddItem("c1", "class2", kind: ClassesConstants.ClassKind, completionMode: CompletionModes.Attended).Apply(new ClassPart { Capacity = 6 });
        courses.AddItem("c1", "class3", kind: ClassesConstants.ClassKind, completionMode: CompletionModes.Attended).Apply(new ClassPart());

        var resource = await SchedulingTestSupport.AddResourceAsync(harness, "Trainer");
        var type = await SchedulingTestSupport.AddTypeAsync(harness, [resource.ItemId]);

        foreach (var classItemId in new[] { "class1", "class2", "class3" })
        {
            courses.Get(classItemId).Alter<ClassPart>(part =>
            {
                part.AppointmentTypeId = type.ItemId;
                part.ResourceIds = [resource.ItemId];
            });
        }

        var start = SchedulingTestSupport.Utc(SchedulingTestSupport.Day.AddDays(7).AddHours(9));
        var session = new SchedulingSession
        {
            AppointmentTypeId = type.ItemId,
            Title = "Forklift practical",
            Capacity = capacity,
            ResourceIds = [resource.ItemId],
            WaitlistMode = SchedulingWaitlistMode.AutoPromote,
            Source = ClassesConstants.SessionSource,
            SourceId = "class1",
            Meetings = [new SchedulingSessionMeeting { StartUtc = start, EndUtc = start.AddHours(2) }],
        };

        Assert.Empty(await harness.RunAsync(services => services.GetRequiredService<ISchedulingSessionService>().SaveAsync(session)));

        return (harness, session);
    }

    internal static async Task<Enrollment> EnrollAsync(CalendarTestHarness h, string userId)
    {
        var result = await h.RunAsync(services => services.GetRequiredService<IEnrollmentService>().EnrollAsync(new EnrollmentRequest { UserId = userId, CourseId = "c1", Source = "Test", SourceId = userId, Actor = "admin" }));

        Assert.NotNull(result.Enrollment);

        return result.Enrollment;
    }

    private static string MeetingUrl(System.Text.Json.JsonElement place)
        => place.TryGetProperty("meetingUrl", out var url) ? url.GetString() : null;

    private static Task<ClassRegistrationResult> RegisterAsync(CalendarTestHarness h, Enrollment enrollment, SchedulingSession session)
        => h.RunAsync(services => services.GetRequiredService<IClassRegistrationService>().RegisterAsync(enrollment.ItemId, "class1", session.ItemId));

    private static Task<SchedulingSession> FindSessionAsync(CalendarTestHarness h, string sessionId)
        => h.RunAsync(services => services.GetRequiredService<ISchedulingSessionService>().FindByIdAsync(sessionId), commit: false);

    private static ContentItem Find(InMemoryCourses courses, string id)
    {
        try
        {
            return id is null ? null : courses.Get(id);
        }
        catch (KeyNotFoundException)
        {
            return null;
        }
    }

    private static UserManager<IUser> Users()
    {
        var users = new Mock<UserManager<IUser>>(new Mock<IUserStore<IUser>>().Object, null, null, null, null, null, null, null, null);

        foreach (var name in new[] { "ana", "ben", "cid" })
        {
            var user = Mock.Of<IUser>(value => value.UserName == name);

            users.Setup(manager => manager.FindByIdAsync(name)).ReturnsAsync(user);
            users.Setup(manager => manager.GetEmailAsync(user)).ReturnsAsync(name + "@example.com");
            users.Setup(manager => manager.GetUserNameAsync(user)).ReturnsAsync(name);
        }

        return users.Object;
    }
}
