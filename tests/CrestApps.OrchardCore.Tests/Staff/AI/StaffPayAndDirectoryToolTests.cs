using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using CrestApps.Core;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.Core.Security;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Staff;
using CrestApps.OrchardCore.Staff.AI;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Teams.Models;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Workforce;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Staff.AI;

/// <summary>
/// <c>setStaffPay</c> changes pay as the Pay card does, through the shared <see cref="StaffPayRules"/>: only with
/// Manage staff pay rates, a confirmed password and a staff member in the caller's scope, never the caller's own pay
/// when the site forbids it, and the change is stored through the staff manager. <c>staffFind</c> filters as the Staff
/// list does and narrows a manager to their people; <c>staffReportingLine</c> answers the caller's own line and their
/// people's; <c>getStaffOrgChart</c> draws the tree the organization chart page draws.
/// </summary>
public sealed class StaffPayAndDirectoryToolTests
{
    public static TheoryData<string> ToolNames => new()
    {
        SetStaffPayTool.TheName,
        FindStaffTool.ToolName,
        ReportingLineTool.ToolName,
        GetStaffOrgChartTool.TheName,
    };

    [Theory]
    [MemberData(nameof(ToolNames))]
    public async Task Tool_RefusesACallerWhoIsNotSignedIn(string toolName)
    {
        // Arrange
        var services = RefusalServices(signedIn: false);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(Create(toolName), services, []);

        // Assert
        Assert.Equal(StaffManagementAIToolBase.NotAllowedMessage, result);
    }

    [Theory]
    [MemberData(nameof(ToolNames))]
    public async Task Tool_RefusesACallerWithoutThePermissionOrScopeOfItsPage(string toolName)
    {
        // Arrange
        var services = RefusalServices(signedIn: true);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(Create(toolName), services, []);

        // Assert
        Assert.Equal(StaffManagementAIToolBase.NotAllowedMessage, result);
    }

    [Fact]
    public async Task SetStaffPay_AddsARaise_KeepsTheEarlierRate_AndStoresItThroughTheStaffManager()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var priya = await WorkforceTests.AddWorkerAsync(harness, "Priya", staff => staff.Put(new StaffPayRates
        {
            Currency = "USD",
            Rates = [new StaffPayRate { EffectiveFrom = new DateOnly(2026, 1, 1), HourlyRate = 30m }],
        }));
        var hr = CalendarTestHarness.User("hr", StaffPermissions.ManageStaff.Name, StaffPermissions.ManageStaffPay.Name);

        // Act
        var result = AgentToolTestContext.ReadJson(await InvokeAsync(harness, hr, new SetStaffPayTool(), new()
        {
            ["staffMemberId"] = priya.ItemId,
            ["addRates"] = new[] { new Dictionary<string, object> { ["effectiveFrom"] = "2026-12-01", ["hourlyRate"] = 32.5m } },
            ["hourlyCost"] = 41.2m,
            ["commissionRate"] = 5m,
        }));
        var stored = await harness.RunAsync(async services => (await services.GetRequiredService<IStaffMemberManager>().FindByIdAsync(priya.ItemId)).TryGet<StaffPayRates>(out var pay) ? pay : null, commit: false);

        // Assert
        Assert.Equal(2, result.GetProperty("pay").GetProperty("rates").GetArrayLength());
        Assert.NotNull(stored);
        Assert.Equal(StaffPayBasis.Hourly, stored.PayBasis);
        Assert.Equal(new[] { 30m, 32.5m }, stored.Rates.OrderBy(rate => rate.EffectiveFrom).Select(rate => rate.HourlyRate));
        Assert.Equal(41.2m, stored.HourlyCost);
        Assert.Equal(5m, stored.CommissionRate);
        Assert.Equal("USD", stored.Currency);
    }

    [Fact]
    public async Task SetStaffPay_SwitchesToSalary_WithDatedRows()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var lee = await WorkforceTests.AddWorkerAsync(harness, "Lee");
        var hr = CalendarTestHarness.User("hr", StaffPermissions.ManageStaff.Name, StaffPermissions.ManageStaffPay.Name);

        // Act
        await InvokeAsync(harness, hr, new SetStaffPayTool(), new()
        {
            ["staffMemberId"] = lee.ItemId,
            ["payBasis"] = "Salary",
            ["salaries"] = new[] { new Dictionary<string, object> { ["effectiveFrom"] = "2026-01-01", ["annualAmount"] = 52000m } },
        });
        var stored = await harness.RunAsync(async services => (await services.GetRequiredService<IStaffMemberManager>().FindByIdAsync(lee.ItemId)).TryGet<StaffPayRates>(out var pay) ? pay : null, commit: false);

        // Assert
        Assert.Equal(StaffPayBasis.Salary, stored.PayBasis);
        Assert.Equal(52000m, Assert.Single(stored.Salaries).AnnualAmount);
        Assert.Equal(52000m, stored.SalaryOn(new DateOnly(2026, 6, 1)));
    }

    [Fact]
    public async Task SetStaffPay_RefusesUntilThePasswordIsConfirmed_AndChangesNothing()
    {
        // Arrange
        await using var harness = await CreateAsync(confirmed: false);
        var priya = await WorkforceTests.AddWorkerAsync(harness, "Priya", staff => staff.Put(new StaffPayRates { Rates = [new StaffPayRate { EffectiveFrom = new DateOnly(2026, 1, 1), HourlyRate = 30m }] }));
        var hr = CalendarTestHarness.User("hr", StaffPermissions.ManageStaff.Name, StaffPermissions.ManageStaffPay.Name);

        // Act
        var result = await InvokeAsync(harness, hr, new SetStaffPayTool(), new() { ["staffMemberId"] = priya.ItemId, ["hourlyCost"] = 99m });
        var stored = await harness.RunAsync(async services => (await services.GetRequiredService<IStaffMemberManager>().FindByIdAsync(priya.ItemId)).TryGet<StaffPayRates>(out var pay) ? pay : null, commit: false);

        // Assert
        Assert.StartsWith("Nothing was saved. Pay is private", result, StringComparison.Ordinal);
        Assert.Contains("/confirm?returnUrl=", result, StringComparison.Ordinal);
        Assert.Null(stored.HourlyCost);
    }

    [Fact]
    public async Task SetStaffPay_RefusesTheCallersOwnPay_WhenTheSiteDoesNotAllowIt_ButNotSomeoneElses()
    {
        // Arrange
        await using var harness = await CreateAsync(configure: services => services.AddStaffOwnPayPolicy<ForbidOwnPay>());
        var self = await WorkforceTests.AddWorkerAsync(harness, "Hana", staff => staff.UserId = "hana");
        var other = await WorkforceTests.AddWorkerAsync(harness, "Omar");
        var hana = CalendarTestHarness.User("hana", StaffPermissions.ManageStaff.Name, StaffPermissions.ManageStaffPay.Name);

        // Act
        var own = await InvokeAsync(harness, hana, new SetStaffPayTool(), new() { ["staffMemberId"] = self.ItemId, ["hourlyCost"] = 99m });
        var theirs = AgentToolTestContext.ReadJson(await InvokeAsync(harness, hana, new SetStaffPayTool(), new() { ["staffMemberId"] = other.ItemId, ["hourlyCost"] = 40m }));

        // Assert
        Assert.StartsWith("Nothing was saved: you can't change your own pay.", own, StringComparison.Ordinal);
        Assert.Equal(40m, theirs.GetProperty("pay").GetProperty("hourlyCost").GetDecimal());
    }

    [Fact]
    public async Task SetStaffPay_RefusesWhatThePayCardRefuses_AndPeopleOutsideTheCallersScope()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var crew = await WorkforceTests.AddTeamAsync(harness, "Crew", TeamKind.Crew);
        await WorkforceTests.AddWorkerAsync(harness, "Marco", staff =>
        {
            staff.UserId = "marco";
            staff.TeamMemberships.Add(new TeamMembership { TeamId = crew.ItemId, Role = TeamMemberRole.Manager });
        });
        var member = await WorkforceTests.AddWorkerAsync(harness, "Luis", staff => staff.TeamMemberships.Add(new TeamMembership { TeamId = crew.ItemId }));
        var stranger = await WorkforceTests.AddWorkerAsync(harness, "Stranger");
        var marco = CalendarTestHarness.User("marco", StaffPermissions.ManageOwnStaff.Name, StaffPermissions.ManageStaffPay.Name);

        // Act
        var commission = await InvokeAsync(harness, marco, new SetStaffPayTool(), new() { ["staffMemberId"] = member.ItemId, ["commissionRate"] = 150m });
        var sameDay = await InvokeAsync(harness, marco, new SetStaffPayTool(), new()
        {
            ["staffMemberId"] = member.ItemId,
            ["rates"] = new[]
            {
                new Dictionary<string, object> { ["effectiveFrom"] = "2026-01-01", ["hourlyRate"] = 20m },
                new Dictionary<string, object> { ["effectiveFrom"] = "2026-01-01", ["hourlyRate"] = 21m },
            },
        });
        var outside = await InvokeAsync(harness, marco, new SetStaffPayTool(), new() { ["staffMemberId"] = stranger.ItemId, ["hourlyCost"] = 10m });
        var nothing = await InvokeAsync(harness, marco, new SetStaffPayTool(), new() { ["staffMemberId"] = member.ItemId });

        // Assert
        Assert.Equal("Nothing was saved: commissionRate must be a percent from 0 to 100.", commission);
        Assert.Equal("Nothing was saved: Two rows start on the same day; keep one.", sameDay);
        Assert.StartsWith("Nothing was saved: No staff member you may see has the id", outside, StringComparison.Ordinal);
        Assert.Equal("Nothing was saved: give at least one part of the pay to change.", nothing);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SetStaffPay_RefusedByTheStaffManager_IsNotSavedByALaterChangeInTheSameMessage(bool hasPay)
    {
        // Arrange
        var rule = new RefuseHighCost();
        await using var harness = await CreateAsync(configure: services => services.AddSingleton<ICatalogEntryHandler<StaffMember>>(rule));
        var priya = await WorkforceTests.AddWorkerAsync(harness, "Priya", staff =>
        {
            if (hasPay)
            {
                staff.Put(new StaffPayRates { HourlyCost = 30m });
            }
        });
        var hr = CalendarTestHarness.User("hr", StaffPermissions.ManageStaff.Name, StaffPermissions.ManageStaffPay.Name);

        // Act: both changes run in one scope, as the tool calls of one chat message do.
        var result = await harness.RunAsync(async services =>
        {
            services.GetRequiredService<FakeUserAccessor>().User = hr;

            var answer = await AgentToolTestContext.InvokeAsync(new SetStaffPayTool(), services, new() { ["staffMemberId"] = priya.ItemId, ["hourlyCost"] = 99m });
            var manager = services.GetRequiredService<IStaffMemberManager>();
            var staff = await manager.FindByIdAsync(priya.ItemId, TestContext.Current.CancellationToken);

            staff.JobTitle = "Lead";
            await manager.UpdateAsync(staff, cancellationToken: TestContext.Current.CancellationToken);

            return answer;
        });
        var stored = await harness.RunAsync(services => services.GetRequiredService<IStaffMemberManager>().FindByIdAsync(priya.ItemId, TestContext.Current.CancellationToken).AsTask(), commit: false);

        // Assert
        Assert.Equal("Nothing was saved: That cost is too high.", result);
        Assert.Equal("Lead", stored.JobTitle);
        Assert.Equal(hasPay, stored.TryGet<StaffPayRates>(out var pay));
        Assert.Equal(hasPay ? 30m : null, pay?.HourlyCost);
    }

    [Fact]
    public async Task StaffFind_FiltersByStatus_PagesThrough_AndNarrowsAManagerToTheirPeople()
    {
        // Arrange
        await using var harness = await CreateAsync();
        await WorkforceTests.AddWorkerAsync(harness, "Ana");
        await WorkforceTests.AddWorkerAsync(harness, "Ben", staff => staff.Status = StaffStatus.OnLeave);
        await WorkforceTests.AddWorkerAsync(harness, "Cy");
        var report = await WorkforceTests.AddWorkerAsync(harness, "Dee");
        var viewer = CalendarTestHarness.User("viewer", StaffPermissions.ViewStaff.Name);

        // Act
        var onLeave = AgentToolTestContext.ReadJson(await InvokeAsync(harness, viewer, new FindStaffTool(), new() { ["status"] = "OnLeave" }));
        var firstPage = AgentToolTestContext.ReadJson(await InvokeAsync(harness, viewer, new FindStaffTool(), new() { ["pageSize"] = 2 }));
        var byId = AgentToolTestContext.ReadJson(await InvokeAsync(harness, viewer, new FindStaffTool(), new() { ["staffMemberId"] = report.ItemId }));
        var badStatus = await InvokeAsync(harness, viewer, new FindStaffTool(), new() { ["status"] = "Retired" });

        // Assert
        Assert.Equal("Ben", Assert.Single(onLeave.GetProperty("staff").EnumerateArray()).GetProperty("name").GetString());
        Assert.Equal(2, firstPage.GetProperty("staff").GetArrayLength());
        Assert.True(firstPage.GetProperty("truncated").GetBoolean());
        Assert.Equal("Dee", Assert.Single(byId.GetProperty("staff").EnumerateArray()).GetProperty("name").GetString());
        Assert.StartsWith("Nothing was found: status must be", badStatus, StringComparison.Ordinal);
    }

    [Fact]
    public async Task StaffFind_ForAManagerWithoutViewStaff_ListsOnlyThePeopleTheyManage()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var manager = await WorkforceTests.AddWorkerAsync(harness, "Mia", staff => staff.UserId = "mia");
        var report = await WorkforceTests.AddWorkerAsync(harness, "Raj", staff => staff.ManagerId = manager.ItemId);
        var stranger = await WorkforceTests.AddWorkerAsync(harness, "Sol");
        var scope = new StaffScope(false, new HashSet<string>(StringComparer.Ordinal), new HashSet<string>([report.ItemId], StringComparer.Ordinal));
        var mia = CalendarTestHarness.User("mia");

        // Act
        var (all, outside) = await harness.RunAsync(async services =>
        {
            services.GetRequiredService<FakeUserAccessor>().User = mia;
            var scoped = new ScopedServices(services, scope);

            return (
                AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new FindStaffTool(), scoped, [])),
                AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new FindStaffTool(), scoped, new() { ["staffMemberId"] = stranger.ItemId })));
        });

        // Assert
        Assert.Equal("Raj", Assert.Single(all.GetProperty("staff").EnumerateArray()).GetProperty("name").GetString());
        Assert.Equal(0, outside.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task StaffReportingLine_GivesTheCallersOwnLine_AndRefusesSomeoneTheyMayNotSee()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var boss = await WorkforceTests.AddWorkerAsync(harness, "Boss");
        var self = await WorkforceTests.AddWorkerAsync(harness, "Kim", staff =>
        {
            staff.UserId = "kim";
            staff.ManagerId = boss.ItemId;
        });
        await WorkforceTests.AddWorkerAsync(harness, "Junior", staff => staff.ManagerId = self.ItemId);
        var stranger = await WorkforceTests.AddWorkerAsync(harness, "Stranger");
        var kim = CalendarTestHarness.User("kim", StaffPermissions.ViewOwnStaffProfile.Name);

        // Act
        var own = AgentToolTestContext.ReadJson(await InvokeAsync(harness, kim, new ReportingLineTool(), []));
        var other = await InvokeAsync(harness, kim, new ReportingLineTool(), new() { ["staffMemberId"] = stranger.ItemId });

        // Assert
        Assert.Equal("Kim", own.GetProperty("name").GetString());
        Assert.Equal("Boss", Assert.Single(own.GetProperty("reportsTo").EnumerateArray()).GetProperty("name").GetString());
        Assert.Equal("Junior", Assert.Single(own.GetProperty("directReports").EnumerateArray()).GetProperty("name").GetString());
        Assert.StartsWith("No staff member you may see has the id", other, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetStaffOrgChart_DrawsEachManagerBeforeTheirReports_AndLeavesOutWhoDoesNotWork()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var ceo = await WorkforceTests.AddWorkerAsync(harness, "Ceo");
        var lead = await WorkforceTests.AddWorkerAsync(harness, "Lead", staff => staff.ManagerId = ceo.ItemId);
        await WorkforceTests.AddWorkerAsync(harness, "Dev", staff => staff.ManagerId = lead.ItemId);
        await WorkforceTests.AddWorkerAsync(harness, "Gone", staff =>
        {
            staff.ManagerId = ceo.ItemId;
            staff.Status = StaffStatus.Suspended;
        });
        var viewer = CalendarTestHarness.User("viewer", StaffPermissions.ViewStaff.Name);

        // Act
        var chart = AgentToolTestContext.ReadJson(await InvokeAsync(harness, viewer, new GetStaffOrgChartTool(), []));
        var people = chart.GetProperty("people").EnumerateArray().Select(person => (Name: person.GetProperty("name").GetString(), Depth: person.GetProperty("depth").GetInt32())).ToArray();

        // Assert
        Assert.Equal(3, chart.GetProperty("count").GetInt32());
        Assert.Equal(new[] { ("Ceo", 0), ("Lead", 1), ("Dev", 2) }, people);
    }

    [Fact]
    public void CompensationAndOrgChartStartups_RegisterTheirTools_ForTheirFeatures()
    {
        // Act
        var pay = GetTools(typeof(CompensationAIToolsStartup));
        var chart = GetTools(typeof(OrgChartAIToolsStartup));

        // Assert
        var setPay = Assert.Single(pay).Value;
        Assert.Equal("Set Staff Pay", setPay.Title);
        Assert.True(setPay.RequiresApproval);
        Assert.True(setPay.IsSelectable());
        Assert.False(Assert.Single(chart).Value.RequiresApproval);
        Assert.Equal(StaffConstants.Features.Compensation, FeatureOf(typeof(CompensationAIToolsStartup)));
        Assert.Equal(StaffConstants.Features.OrgChart, FeatureOf(typeof(OrgChartAIToolsStartup)));
        Assert.Contains(AIFeatureIds.Agent, typeof(CompensationAIToolsStartup).GetCustomAttributes(typeof(RequireFeaturesAttribute), false).Cast<RequireFeaturesAttribute>().Single().RequiredFeatureNames);
        Assert.Contains(AIFeatureIds.Agent, typeof(OrgChartAIToolsStartup).GetCustomAttributes(typeof(RequireFeaturesAttribute), false).Cast<RequireFeaturesAttribute>().Single().RequiredFeatureNames);
    }

    private static string FeatureOf(Type startup)
        => startup.GetCustomAttributes(typeof(FeatureAttribute), false).Cast<FeatureAttribute>().Single().FeatureName;

    private static IReadOnlyDictionary<string, AIToolDefinitionEntry> GetTools(Type startupType)
    {
        var services = new ServiceCollection();
        var constructor = startupType.GetConstructors().Single();
        var arguments = constructor.GetParameters()
            .Select(parameter => Activator.CreateInstance(typeof(PassThroughStringLocalizer<>).MakeGenericType(parameter.ParameterType.GetGenericArguments()[0])))
            .ToArray();

        ((StartupBase)constructor.Invoke(arguments)).ConfigureServices(services);

        using var provider = services.BuildServiceProvider();

        return provider.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value.Tools;
    }

    private static Task<string> InvokeAsync(CalendarTestHarness harness, ClaimsPrincipal caller, AIFunction tool, Dictionary<string, object> arguments)
        => harness.RunAsync(services =>
        {
            services.GetRequiredService<FakeUserAccessor>().User = caller;

            return AgentToolTestContext.InvokeAsync(tool, services, arguments);
        });

    private static Task<CalendarTestHarness> CreateAsync(bool confirmed = true, Action<IServiceCollection> configure = null)
        => WorkforceTests.CreateAsync(services =>
        {
            services.AddSingleton<FakeUserAccessor>();
            services.AddSingleton<IUserAccessor>(provider => provider.GetRequiredService<FakeUserAccessor>());
            services.AddSingleton(new PasswordConfirmationDouble { Confirmed = confirmed });
            services.AddSingleton<CrestApps.OrchardCore.Users.IPasswordConfirmation>(provider => provider.GetRequiredService<PasswordConfirmationDouble>());
            services.AddSingleton<IHttpContextAccessor>(provider => new FixedHttpContextAccessor
            {
                HttpContext = new DefaultHttpContext { RequestServices = provider },
            });

            var localClock = new Mock<ILocalClock>();
            localClock.Setup(clock => clock.ConvertToLocalAsync(It.IsAny<DateTimeOffset>())).ReturnsAsync((DateTimeOffset value) => value);
            services.AddSingleton(localClock.Object);

            configure?.Invoke(services);
        });

    private static ServiceProvider RefusalServices(bool signedIn)
    {
        var services = AgentToolTestContext.CreateServices(signedIn, authorize: (_, _) => false);
        var scope = new Mock<IStaffScopeService>();

        scope.Setup(service => service.GetScopeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<CancellationToken>())).ReturnsAsync(StaffScope.None);
        services.AddSingleton(scope.Object);

        return services.BuildServiceProvider();
    }

    private static AIFunction Create(string toolName)
        => toolName switch
        {
            SetStaffPayTool.TheName => new SetStaffPayTool(),
            FindStaffTool.ToolName => new FindStaffTool(),
            ReportingLineTool.ToolName => new ReportingLineTool(),
            _ => new GetStaffOrgChartTool(),
        };

    // Resolves everything from the harness's scope, except the staff scope, which a test sets.
    private sealed class ScopedServices : IServiceProvider
    {
        private readonly IServiceProvider _inner;
        private readonly IStaffScopeService _scope;

        public ScopedServices(IServiceProvider inner, StaffScope scope)
        {
            _inner = inner;
            var scopeDouble = new Mock<IStaffScopeService>();
            scopeDouble.Setup(service => service.GetScopeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<CancellationToken>())).ReturnsAsync(scope);
            scopeDouble.Setup(service => service.CanManageAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<StaffMember>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((ClaimsPrincipal _, StaffMember member, CancellationToken _) => scope.StaffMemberIds.Contains(member.ItemId));
            _scope = scopeDouble.Object;
        }

        public object GetService(Type serviceType)
            => serviceType == typeof(IStaffScopeService) ? _scope : _inner.GetService(serviceType);
    }

    private sealed class RefuseHighCost : CatalogEntryHandlerBase<StaffMember>
    {
        public override Task ValidatingAsync(ValidatingContext<StaffMember> context, CancellationToken cancellationToken = default)
        {
            if (context.Model.TryGet<StaffPayRates>(out var pay) && pay.HourlyCost > 50m)
            {
                context.Result.Fail(new ValidationResult("That cost is too high."));
            }

            return Task.CompletedTask;
        }
    }

    private sealed class ForbidOwnPay : IStaffOwnPayPolicy
    {
        public Task<bool> AllowsChangingOwnPayAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(false);
    }

    private sealed class FakeUserAccessor : IUserAccessor
    {
        public ClaimsPrincipal User { get; set; }
    }

    private sealed class FixedHttpContextAccessor : IHttpContextAccessor
    {
        public HttpContext HttpContext { get; set; }
    }
}
