using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Accounts.Core.Indexes;
using CrestApps.OrchardCore.Accounts.Core.Services;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Learning.Commerce;
using CrestApps.OrchardCore.Learning.Commerce.AITools;
using CrestApps.OrchardCore.Learning.Commerce.Core;
using CrestApps.OrchardCore.Learning.Commerce.Core.Indexes;
using CrestApps.OrchardCore.Learning.Commerce.Models;
using CrestApps.OrchardCore.Learning.Commerce.Services;
using CrestApps.OrchardCore.Learning.Core.AI;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Users;
using static CrestApps.OrchardCore.Tests.Learning.Tools.LearningToolTestKit;

namespace CrestApps.OrchardCore.Tests.Learning.Tools.Seats;

/// <summary>
/// The seat tools act as the Learning seats page of the customer portal does: only for an admin of the signed-in person's
/// own account, only on that account's pools and seats, giving seats to its members, inviting by e-mail and taking seats
/// back; the Learning Seats Agent carries exactly these four tools.
/// </summary>
public sealed class LearningSeatToolsTests
{
    internal static readonly (string Name, bool RequiresApproval, Func<AIFunction> Create)[] Tools =
    [
        (ListMyLearningSeatsTool.TheName, false, () => new ListMyLearningSeatsTool()),
        (GiveLearningSeatTool.TheName, true, () => new GiveLearningSeatTool()),
        (InviteToLearningSeatTool.TheName, true, () => new InviteToLearningSeatTool()),
        (TakeBackLearningSeatTool.TheName, true, () => new TakeBackLearningSeatTool()),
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
    public async Task Tool_RefusesSomeoneWhoIsNotSignedIn_OrNotAnAccountAdmin_AndChangesNothing(string toolName)
    {
        // Arrange
        var (h, pool, _) = await CreateAsync();
        await using var _ = h;
        var tool = Tools.Single(candidate => candidate.Name == toolName).Create();
        var arguments = new Dictionary<string, object> { ["poolId"] = pool.ItemId, ["member"] = "ana", ["email"] = "new@example.com", ["seatId"] = "seat" };

        // Act
        var anonymous = await InvokeAsync(h, tool, Anonymous, arguments);
        var member = await InvokeAsync(h, tool, User("ana"), arguments);
        var seats = await h.RunAsync(services => services.GetRequiredService<ILicensePoolService>().ListSeatsAsync(pool.ItemId), commit: false);

        // Assert
        Assert.Equal(LearningToolBase.SignInRequired, anonymous);
        Assert.StartsWith("Nothing was done: the user is not an admin of a customer account", Assert.IsType<string>(member), StringComparison.Ordinal);
        Assert.Empty(seats);
    }

    [Fact]
    public async Task GiveListInviteAndTakeBack_WorkOnTheAdminsOwnAccount_AndTheSeatEnrollsItsHolder()
    {
        // Arrange
        var (h, pool, otherPool) = await CreateAsync();
        await using var _ = h;
        var boss = User("boss");

        // Act
        var stranger = await InvokeAsync(h, new GiveLearningSeatTool(), boss, new() { ["poolId"] = pool.ItemId, ["member"] = "zoe" });
        var otherAccount = await InvokeAsync(h, new GiveLearningSeatTool(), boss, new() { ["poolId"] = otherPool.ItemId, ["member"] = "ana" });
        var given = Parse(await InvokeAsync(h, new GiveLearningSeatTool(), boss, new() { ["poolId"] = pool.ItemId, ["member"] = "ana@example.com" }));
        var invited = Parse(await InvokeAsync(h, new InviteToLearningSeatTool(), boss, new() { ["poolId"] = pool.ItemId, ["email"] = "new@example.com" }));
        var listed = Parse(await InvokeAsync(h, new ListMyLearningSeatsTool(), boss));
        var anaSeat = given.GetProperty("seat").GetProperty("seatId").GetString();
        var otherSeat = await InvokeAsync(h, new TakeBackLearningSeatTool(), boss, new() { ["seatId"] = "not-ours" });
        var takenBack = Parse(await InvokeAsync(h, new TakeBackLearningSeatTool(), boss, new() { ["seatId"] = anaSeat }));
        var anaEnrollment = Assert.Single(await h.RunAsync(services => services.GetRequiredService<IEnrollmentStore>().ListByCourseForUserAsync("ana", "c1"), commit: false));
        var remaining = await h.RunAsync(services => services.GetRequiredService<ILicensePoolService>().GetRemainingAsync(pool), commit: false);

        // Assert
        Assert.StartsWith("Nothing was done: 'zoe' is not a member of the account", Assert.IsType<string>(stranger), StringComparison.Ordinal);
        Assert.StartsWith("Nothing was done:", Assert.IsType<string>(otherAccount), StringComparison.Ordinal);
        Assert.Equal("Assigned", given.GetProperty("seat").GetProperty("state").GetString());
        Assert.Equal("Invited", invited.GetProperty("seat").GetProperty("state").GetString());
        var listedPool = Assert.Single(listed.GetProperty("pools").EnumerateArray());
        Assert.Equal(pool.ItemId, listedPool.GetProperty("poolId").GetString());
        Assert.Equal(1, listedPool.GetProperty("seatsLeft").GetInt32());
        Assert.Equal(2, listedPool.GetProperty("seats").GetArrayLength());
        Assert.Contains(listedPool.GetProperty("seats").EnumerateArray(), seat => seat.GetProperty("holder").GetString() == "ana" && seat.GetProperty("enrollmentStatus").GetString() == "Active");
        Assert.Equal(new[] { "boss" }, listedPool.GetProperty("membersWithoutSeat").EnumerateArray().Select(member => member.GetProperty("userName").GetString()));
        Assert.StartsWith("Nothing was done: 'not-ours' is not a seat", Assert.IsType<string>(otherSeat), StringComparison.Ordinal);
        Assert.Equal("The seat has been taken back and is free again.", takenBack.GetProperty("message").GetString());
        Assert.NotEqual(EnrollmentStatus.Active, anaEnrollment.Status);
        Assert.Equal(2, remaining);
    }

    [Theory]
    [MemberData(nameof(ToolNames))]
    public void Tool_IsRegisteredOnLearningCommerce_WithItsTextsAndApproval(string toolName)
    {
        // Act
        var tools = GetTools(typeof(CrestApps.OrchardCore.Learning.Commerce.AIToolsStartup));
        var (feature, required) = GetFeatures(typeof(CrestApps.OrchardCore.Learning.Commerce.AIToolsStartup));
        var expected = Tools.Single(candidate => candidate.Name == toolName);

        // Assert
        Assert.True(tools.TryGetValue(toolName, out var tool), $"The tool '{toolName}' is not registered.");
        Assert.False(string.IsNullOrWhiteSpace(tool.Title));
        Assert.NotEqual(toolName, tool.Title);
        Assert.False(string.IsNullOrWhiteSpace(tool.Description));
        Assert.Equal("Learning", tool.Category);
        Assert.True(tool.IsSelectable());
        Assert.Equal(expected.RequiresApproval, tool.RequiresApproval);
        Assert.Equal(toolName, expected.Create().Name);
        Assert.Equal(LearningCommerceConstants.Feature, feature);
        Assert.Contains(AIFeatureIds.Agent, required);
    }

    [Fact]
    public void LearningSeatsAgent_CarriesExactlyTheFourSeatTools()
    {
        // Act
        var agent = GetAgents(typeof(CrestApps.OrchardCore.Learning.Commerce.AIToolsStartup))[CrestApps.OrchardCore.Learning.Commerce.AIToolsStartup.AgentName];

        // Assert
        Assert.Equal("learning-seats-agent", agent.Name);
        Assert.Equal("Learning Seats Agent", agent.DisplayText);
        Assert.Equal(Tools.Select(tool => tool.Name).Order(StringComparer.Ordinal), agent.ToolNames.Order(StringComparer.Ordinal));
        Assert.False(string.IsNullOrWhiteSpace(agent.Description));
        Assert.False(string.IsNullOrWhiteSpace(agent.Instructions));
    }

    private static async Task<(CalendarTestHarness Harness, LicensePool Pool, LicensePool OtherPool)> CreateAsync()
    {
        var account = new ContentItem { ContentItemId = "acme", ContentType = "Account", DisplayText = "Acme", Latest = true, Published = true };

        account.Apply(new AccountMembersPart
        {
            Members =
            [
                new AccountMember { UserId = "boss", UserName = "boss", Email = "boss@example.com", Role = AccountMemberRole.Admin },
                new AccountMember { UserId = "ana", UserName = "ana", Email = "ana@example.com" },
            ],
        });

        var other = new ContentItem { ContentItemId = "other", ContentType = "Account", DisplayText = "Other", Latest = true, Published = true };

        other.Apply(new AccountMembersPart { Members = [new AccountMember { UserId = "olga", UserName = "olga", Email = "olga@example.com", Role = AccountMemberRole.Admin }] });

        var (harness, courses, _) = await LearningTestHarness.CreateAsync(
            services =>
            {
                var content = new Mock<IContentManager>();

                content.Setup(manager => manager.GetAsync("acme", It.IsAny<VersionOptions>())).ReturnsAsync(account);
                content.Setup(manager => manager.GetAsync("other", It.IsAny<VersionOptions>())).ReturnsAsync(other);
                services.RemoveAll<IContentManager>();
                services.AddSingleton(content.Object);
                services.AddSingleton(Users());

                var members = new Mock<IAccountMemberService>();

                members.Setup(service => service.FindAccountAsync("boss", It.IsAny<CancellationToken>())).ReturnsAsync(account);
                members.Setup(service => service.FindAccountAsync("ana", It.IsAny<CancellationToken>())).ReturnsAsync(account);
                members.Setup(service => service.FindAccountAsync("olga", It.IsAny<CancellationToken>())).ReturnsAsync(other);
                services.AddSingleton(members.Object);
                services.AddScoped<AccountInvitationStore>();
                services.AddScoped<IAccountInvitationService, DefaultAccountInvitationService>();
                services.AddLearningCommerceCore();
                services.AddScoped<LearningSeatsPortal>();
                AddToolServices(services);
            },
            async schemaBuilder =>
            {
                await LearningCommerceIndexSchema.CreateAsync(schemaBuilder);
                await AccountInvitationIndexSchema.CreateAsync(schemaBuilder);
            },
            [.. LearningCommerceIndexProviders.All(), new AccountInvitationIndexProvider()],
            [LearningCommerceConstants.CollectionName, LearningCommerceConstants.SeatLedgerCollectionName, AccountsConstants.InvitationsCollectionName]);

        courses.AddCourse("c1");
        courses.AddItem("c1", "lesson");

        var pool = await harness.RunAsync(services => services.GetRequiredService<ILicensePoolService>().CreateAsync(new LicensePool { AccountId = "acme", CourseId = "c1", Title = "Safety", Seats = 3, OrderId = "o1", LineId = "l1" }));
        var otherPool = await harness.RunAsync(services => services.GetRequiredService<ILicensePoolService>().CreateAsync(new LicensePool { AccountId = "other", CourseId = "c1", Title = "Safety", Seats = 2, OrderId = "o2", LineId = "l2" }));

        return (harness, pool, otherPool);
    }

    private static UserManager<IUser> Users()
    {
        var users = new Mock<UserManager<IUser>>(new Mock<IUserStore<IUser>>().Object, null, null, null, null, null, null, null, null);

        foreach (var name in new[] { "boss", "ana", "new", "olga" })
        {
            var user = Mock.Of<IUser>(value => value.UserName == name);

            users.Setup(manager => manager.FindByIdAsync(name)).ReturnsAsync(user);
            users.Setup(manager => manager.GetEmailAsync(user)).ReturnsAsync(name + "@example.com");
            users.Setup(manager => manager.GetUserNameAsync(user)).ReturnsAsync(name);
            users.Setup(manager => manager.IsEmailConfirmedAsync(user)).ReturnsAsync(true);
        }

        return users.Object;
    }
}
