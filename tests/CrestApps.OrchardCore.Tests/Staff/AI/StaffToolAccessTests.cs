using System.Security.Claims;
using CrestApps.Core;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Staff;
using CrestApps.OrchardCore.Staff.AI;
using CrestApps.OrchardCore.Staff.AI.Access;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.AI.Access;
using CrestApps.OrchardCore.Tests.Payroll;
using CrestApps.OrchardCore.Users;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Staff.AI;

/// <summary>
/// Who may call the staff tools that work on one person: the people the staff pages open that person for. The caller manages
/// Ana, Dana and Petra, and not Ben.
/// </summary>
public sealed class StaffToolAccessTests
{
    private static readonly StaffScope _ownPeople = new(
        false,
        new HashSet<string>(StringComparer.Ordinal) { "sales" },
        new HashSet<string>(StringComparer.Ordinal) { "ana", "dana", "petra" });

    [Fact]
    public async Task AManager_ReadsTheRecordsOfTheirPeople()
    {
        // Arrange
        using var services = CreateServices(_ownPeople);

        // Act
        var own = await AIToolAccessTestServices.DecideAsync(GetStaffMemberTool.TheName, services, new() { ["staffMemberId"] = "ana" });
        var foreign = await AIToolAccessTestServices.DecideAsync(GetStaffMemberTool.TheName, services, new() { ["staffMemberId"] = "ben" });
        var missing = await AIToolAccessTestServices.DecideAsync(GetStaffMemberTool.TheName, services, new() { ["staffMemberId"] = "nobody" });

        // Assert
        Assert.True(own.IsAllowed);
        AssertSameRefusal(foreign, missing);
    }

    [Fact]
    public async Task APerson_ReadsTheirOwnRecord()
    {
        // Arrange
        using var services = CreateServices(StaffScope.None);

        // Act
        var own = await AIToolAccessTestServices.DecideAsync(GetStaffMemberTool.TheName, services, new() { ["name"] = "Me" });
        var other = await AIToolAccessTestServices.DecideAsync(GetStaffMemberTool.TheName, services, new() { ["name"] = "Ana" });

        // Assert
        Assert.True(own.IsAllowed);
        Assert.False(other.IsAllowed);
    }

    [Fact]
    public async Task WhoeverMayViewStaff_ReadsAnyone_AndHearsThatNobodyMatches()
    {
        // Arrange
        using var services = CreateServices(StaffScope.None, StaffPermissions.ViewStaff);

        // Act
        var found = await AIToolAccessTestServices.DecideAsync(GetStaffMemberTool.TheName, services, new() { ["employeeNumber"] = 7 });
        var missing = await AIToolAccessTestServices.DecideAsync(GetStaffMemberTool.TheName, services, new() { ["name"] = "Nobody" });

        // Assert
        Assert.True(found.IsAllowed);
        Assert.True(missing.IsAllowed);
    }

    [Theory]
    [InlineData("dana", false, true, false)]
    [InlineData("dana", true, false, true)]
    [InlineData("petra", false, false, true)]
    public async Task ARecordWithADateOfBirth_AlsoNeedsThePermissionToSeeIt(string staffMemberId, bool seesSensitiveData, bool seesPay, bool expected)
    {
        // Arrange
        var held = new List<Permission>();

        if (seesSensitiveData)
        {
            held.Add(StaffPermissions.ViewSensitiveStaffData);
        }

        if (seesPay)
        {
            held.Add(StaffPermissions.ManageStaffPay);
        }

        using var services = CreateServices(_ownPeople, [.. held]);

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(GetStaffMemberTool.TheName, services, new() { ["staffMemberId"] = staffMemberId });

        // Assert
        Assert.Equal(expected, decision.IsAllowed);
    }

    [Theory]
    [InlineData("petra", true, true, true)]
    [InlineData("petra", false, true, false)]
    [InlineData("petra", true, false, false)]
    [InlineData("ben", true, true, false)]
    public async Task Pay_NeedsThePermissionToManageIt_AndThePassword(string staffMemberId, bool seesPay, bool confirmed, bool expected)
    {
        // Arrange
        using var services = CreateServices(_ownPeople, seesPay ? [StaffPermissions.ManageStaffPay] : []);

        services.GetRequiredService<FakeConnectionPasswordConfirmation>().Confirmed = confirmed;

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(GetStaffPayTool.TheName, services, new() { ["staffMemberId"] = staffMemberId });

        // Assert
        Assert.Equal(expected, decision.IsAllowed);
        Assert.Equal(seesPay && !confirmed, decision.Reason?.Contains(FakeConnectionPasswordConfirmation.Url, StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task AManager_SavesTheirPeople_AndAddsNewOnes()
    {
        // Arrange
        using var services = CreateServices(_ownPeople);

        // Act
        var own = await AIToolAccessTestServices.DecideAsync(SaveStaffMemberTool.TheName, services, new() { ["staffMemberId"] = "ana", ["jobTitle"] = "Lead" });
        var added = await AIToolAccessTestServices.DecideAsync(SaveStaffMemberTool.TheName, services, new() { ["displayName"] = "Carl" });
        var foreign = await AIToolAccessTestServices.DecideAsync(SaveStaffMemberTool.TheName, services, new() { ["staffMemberId"] = "ben" });
        var missing = await AIToolAccessTestServices.DecideAsync(SaveStaffMemberTool.TheName, services, new() { ["staffMemberId"] = "nobody" });

        // Assert
        Assert.True(own.IsAllowed);
        Assert.True(added.IsAllowed);
        Assert.False(foreign.IsAllowed);
        Assert.False(missing.IsAllowed);
        Assert.Equal(foreign.Reason.Replace("ben", "nobody", StringComparison.Ordinal), missing.Reason);
    }

    [Theory]
    [InlineData(SaveStaffMemberTool.TheName)]
    [InlineData(TerminateStaffMemberTool.TheName)]
    public async Task SomebodyWhoManagesNobody_IsRefused(string toolName)
    {
        // Arrange
        using var services = CreateServices(StaffScope.None, StaffPermissions.ViewStaff);

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(toolName, services, new() { ["staffMemberId"] = "ana" });

        // Assert
        Assert.False(decision.IsAllowed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ChangingTheDateOfBirth_NeedsThePermissionToSeeIt(bool seesSensitiveData)
    {
        // Arrange
        using var services = CreateServices(StaffScope.Everyone, seesSensitiveData ? [StaffPermissions.ViewSensitiveStaffData] : []);

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(SaveStaffMemberTool.TheName, services, new()
        {
            ["staffMemberId"] = "ana",
            ["dateOfBirth"] = "1990-04-01",
        });

        // Assert
        Assert.Equal(seesSensitiveData, decision.IsAllowed);
    }

    [Theory]
    [InlineData("sales", false, true)]
    [InlineData("billing", false, false)]
    [InlineData("billing", true, true)]
    public async Task AManager_AddsPeopleOnlyToTheirTeams(string teamId, bool managesEveryone, bool expected)
    {
        // Arrange
        using var services = CreateServices(managesEveryone ? StaffScope.Everyone : _ownPeople);

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(SaveStaffMemberTool.TheName, services, new()
        {
            ["staffMemberId"] = "ana",
            ["teamMemberships"] = new[] { new { teamId } },
        });

        // Assert
        Assert.Equal(expected, decision.IsAllowed);
    }

    [Theory]
    [InlineData("staffMemberId", "ana", true)]
    [InlineData("staffMemberId", "ben", false)]
    [InlineData("email", "ana@example.com", true)]
    [InlineData("email", "ben@example.com", false)]
    [InlineData("name", "Ana", false)]
    public async Task AManager_TerminatesOnlyTheirPeople_NamedWithoutDoubt(string argumentName, string value, bool expected)
    {
        // Arrange
        using var services = CreateServices(_ownPeople);

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(TerminateStaffMemberTool.TheName, services, new() { [argumentName] = value });

        // Assert
        Assert.Equal(expected, decision.IsAllowed);
    }

    [Fact]
    public async Task WhoeverManagesEveryone_MayLookForThePersonToTerminate()
    {
        // Arrange
        using var services = CreateServices(StaffScope.Everyone);

        // Act
        var decision = await AIToolAccessTestServices.DecideAsync(TerminateStaffMemberTool.TheName, services, new() { ["name"] = "Ana" });

        // Assert
        Assert.True(decision.IsAllowed);
    }

    [Fact]
    public async Task TheTools_CanBePicked_ByWhoeverManagesSomebody()
    {
        // Arrange
        using var manager = CreateServices(_ownPeople);
        using var nobody = CreateServices(StaffScope.None);
        var user = new ClaimsPrincipal(new ClaimsIdentity("test"));

        // Act & Assert
        Assert.True(await ActivatorUtilities.CreateInstance<ManageStaffMemberPolicy>(manager).CanOfferAsync(user));
        Assert.True(await ActivatorUtilities.CreateInstance<ViewStaffRecordPolicy>(manager).CanOfferAsync(user));
        Assert.False(await ActivatorUtilities.CreateInstance<ManageStaffMemberPolicy>(nobody).CanOfferAsync(user));
        Assert.False(await ActivatorUtilities.CreateInstance<ViewStaffRecordPolicy>(nobody).CanOfferAsync(user));
    }

    private static void AssertSameRefusal(AIToolAccessDecision first, AIToolAccessDecision second)
    {
        Assert.False(first.IsAllowed);
        Assert.False(second.IsAllowed);
        Assert.False(string.IsNullOrWhiteSpace(first.Reason));
        Assert.Equal(first.Reason, second.Reason);
    }

    private static ServiceProvider CreateServices(StaffScope scope, params Permission[] held)
    {
        var dana = new StaffMember { ItemId = "dana", DisplayName = "Dana", DateOfBirth = new DateOnly(1990, 4, 1) };
        var petra = new StaffMember { ItemId = "petra", DisplayName = "Petra" };

        petra.Put(new StaffPayRates { Rates = [new StaffPayRate { EffectiveFrom = new DateOnly(2026, 1, 1), HourlyRate = 20 }] });

        StaffMember[] people =
        [
            new StaffMember { ItemId = "ana", DisplayName = "Ana", Email = "ana@example.com" },
            new StaffMember { ItemId = "ben", DisplayName = "Ben", Email = "ben@example.com", EmployeeNumber = "7" },
            new StaffMember { ItemId = "me", DisplayName = "Me", UserId = AgentToolTestContext.UserId },
            dana,
            petra,
        ];

        var staffManager = new Mock<IStaffMemberManager>();
        staffManager.Setup(manager => manager.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, CancellationToken _) => ValueTask.FromResult(people.FirstOrDefault(person => person.ItemId == id)));
        staffManager.Setup(manager => manager.FindByEmployeeNumberAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string number, CancellationToken _) => Task.FromResult(people.FirstOrDefault(person => person.EmployeeNumber == number)));
        staffManager.Setup(manager => manager.SearchAsync(It.IsAny<StaffQuery>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .Returns((StaffQuery query, int _, int _, CancellationToken _) =>
            {
                List<StaffMember> found = people.Where(person => person.DisplayName == query.Search || person.Email == query.Search).ToList();

                return Task.FromResult<(int, IReadOnlyList<StaffMember>)>((found.Count, found));
            });

        var scopeService = new Mock<IStaffScopeService>();
        scopeService.Setup(service => service.GetScopeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<CancellationToken>())).ReturnsAsync(scope);
        scopeService.Setup(service => service.CanManageAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<StaffMember>(), It.IsAny<CancellationToken>()))
            .Returns((ClaimsPrincipal _, StaffMember person, CancellationToken _) => Task.FromResult(scope.Covers(person, new DateOnly(2026, 11, 9))));

        var services = AgentToolTestContext.CreateServices(authorize: (permission, _) => held.Contains(permission));

        services.AddSingleton(staffManager.Object);
        services.AddSingleton(scopeService.Object);
        services.AddSingleton<FakeConnectionPasswordConfirmation>();
        services.AddSingleton<IConnectionPasswordConfirmation>(provider => provider.GetRequiredService<FakeConnectionPasswordConfirmation>());

        return services.BuildServiceProvider();
    }
}
