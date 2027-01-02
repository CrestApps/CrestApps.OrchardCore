using System.Security.Claims;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Projects;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.ResourcePlanning;
using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.ResourcePlanning.Services;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Testing;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// Resource planning on a real tenant set up from the Professional Services recipe: a project task that needs a
/// work role shows as a role demand; booking confirmed hours of a technician for it fills the demand and the task is
/// assigned to them; their capacity counts the hours; confirming more than they can work is refused without a reason;
/// and cancelling the task releases its allocations. The tests run in the tenant's scope as the administrator user and
/// sign no one in, so the Session Policy feature the recipe turns on doesn't apply.
/// </summary>
[Collection(ProfessionalServicesCollection.Name)]
public sealed class ResourcePlanningWorkflowTests
{
    // The Technician work role of the Professional Services recipe.
    private const string Technician = "wmkhemnw5239y5r6p8nbw6bb25";

    private readonly ProfessionalServicesTestHost _host;

    public ResourcePlanningWorkflowTests(ProfessionalServicesTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task RoleDemand_Filled_Assigned_Counted_ThenReleasedWhenCancelled()
    {
        // Arrange: a technician on a 40-hour contract, and a project starting next Monday with a 16-hour task that needs
        // a technician.
        var tenant = await _host.CreateTenantAsync(ResourcePlanningConstants.Features.ResourcePlanning);
        var (staffMemberId, userId) = await TechnicianAsync(tenant);
        var (task, start) = await RoleDemandAsync(tenant);
        var item = new RecordRef(ProjectsConstants.RecordKinds.ProjectTask, task.ItemId);

        // Act 1: the demand is on the board's role rows.
        var demands = await _host.InTenantAsync(tenant, async services => await services.GetRequiredService<IWorkItemDirectory>().ListAsync(new WorkItemQuery
        {
            FromUtc = start.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc).AddDays(-1),
            ToUtc = start.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc).AddDays(14),
            IncludeRoleDemands = true,
        }, await AdministratorAsync(services), TestContext.Current.CancellationToken));

        // Act 2: book the technician for it, confirmed, giving them the task.
        var booked = await _host.InTenantAsync(tenant, async services => await services.GetRequiredService<IAllocationService>().BookAsync(new AllocationRequest
        {
            WorkItem = item,
            StaffMemberId = staffMemberId,
            WorkRoleId = Technician,
            StartDate = start,
            EndDate = start.AddDays(1),
            MinutesPerDay = 480,
            Kind = AllocationKind.Hard,
            AssignWorkItem = true,
            IdempotencyKey = $"{item}:{staffMemberId}",
        }, await AdministratorAsync(services), TestContext.Current.CancellationToken));
        var assignee = await _host.InTenantAsync(tenant, async services => (await services.GetRequiredService<IProjectTaskService>().FindAsync(task.ItemId, TestContext.Current.CancellationToken)).AssigneeUserId);
        var capacity = await _host.InTenantAsync(tenant, services => services.GetRequiredService<ICapacityService>().GetCapacityAsync([staffMemberId], start, start.AddDays(4), new CapacityOptions { IncludeWorkItems = true }, TestContext.Current.CancellationToken));

        // Act 3: confirm two more hours on the first day, without a reason.
        var over = await _host.InTenantAsync(tenant, async services => await services.GetRequiredService<IAllocationService>().BookAsync(new AllocationRequest
        {
            StaffMemberId = staffMemberId,
            StartDate = start,
            EndDate = start,
            MinutesPerDay = 120,
            Kind = AllocationKind.Hard,
        }, await AdministratorAsync(services), TestContext.Current.CancellationToken));

        // Act 4: cancel the task.
        var cancelled = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IProjectTaskService>().SetStatusAsync(task.ItemId, ProjectTaskStatus.Cancelled, "pm", TestContext.Current.CancellationToken));
        var allocation = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IAllocationService>().FindAsync(booked.Allocation.ItemId, TestContext.Current.CancellationToken));

        // Assert
        Assert.Contains(demands, demand => demand.Item == item && demand.IsRoleDemand && demand.WorkRoleId == Technician);
        Assert.True(booked.Succeeded, string.Join(" ", booked.Errors));
        Assert.Empty(booked.Warnings);
        Assert.Equal(userId, assignee);
        var person = Assert.Single(capacity);
        Assert.Equal([480, 480, 0, 0, 0], person.Result.Cells.Select(cell => cell.DemandMinutes));
        Assert.Equal(2400, person.Result.CapacityMinutes);
        Assert.False(over.Succeeded);
        Assert.True(over.RequiresOverride);
        Assert.True(cancelled.Succeeded, string.Join(" ", cancelled.Errors));
        Assert.Equal(AllocationStatus.Released, allocation.Status);
    }

    [Fact]
    public async Task TwoPlanners_BookTheSameHoursAtOnce_OnlyOneIsConfirmed()
    {
        // Arrange: a technician who can work eight hours on Monday, and two planners each confirming
        // five of them at the same moment, each still holding its unit of work open for a moment after booking, as a
        // request does while its page is drawn.
        var tenant = await _host.CreateTenantAsync(ResourcePlanningConstants.Features.ResourcePlanning);
        var (staffMemberId, _) = await TechnicianAsync(tenant);
        var (_, start) = await RoleDemandAsync(tenant);
        var bothBooked = new RaceWindow(2, TimeSpan.FromMilliseconds(500));

        // Act
        var results = await Task.WhenAll(Enumerable.Range(0, 2).Select(planner => Task.Run(() => _host.InTenantAsync(tenant, async services =>
        {
            var booked = await services.GetRequiredService<IAllocationService>().BookAsync(new AllocationRequest
            {
                StaffMemberId = staffMemberId,
                StartDate = start,
                EndDate = start,
                MinutesPerDay = 300,
                Kind = AllocationKind.Hard,
                Notes = $"Planner {planner}",
            }, await AdministratorAsync(services), TestContext.Current.CancellationToken);

            // The booking is not stored before its request ends, so the other planner gets time to book too.
            await bothBooked.ArriveAsync(TestContext.Current.CancellationToken);

            return booked;
        }), TestContext.Current.CancellationToken)));
        var capacity = await _host.InTenantAsync(tenant, services => services.GetRequiredService<ICapacityService>().GetCapacityAsync([staffMemberId], start, start, new CapacityOptions(), TestContext.Current.CancellationToken));

        // Assert: one is confirmed; the other is told the technician is full, and the day holds five hours, not ten.
        Assert.Single(results, result => result.Succeeded);
        Assert.Single(results, result => !result.Succeeded && result.RequiresOverride);
        Assert.Equal(300, Assert.Single(Assert.Single(capacity).Result.Cells).DemandMinutes);
    }
    private Task<(string StaffMemberId, string UserId)> TechnicianAsync(TestTenant tenant)
        => _host.InTenantAsync(tenant, async services =>
        {
            var users = services.GetRequiredService<UserManager<IUser>>();
            var created = await users.CreateAsync(new User { UserName = "tech-rp", Email = "tech-rp@example.com", EmailConfirmed = true }, TestSiteLogin.Password);

            Assert.True(created.Succeeded, string.Join(" ", created.Errors.Select(error => error.Description)));

            var user = (User)await users.FindByNameAsync("tech-rp");
            var staff = services.GetRequiredService<IStaffMemberManager>();
            var member = await staff.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            member.DisplayName = "Tech RP";
            member.UserId = user.UserId;
            member.TimeZoneId = "America/New_York";
            member.ContractedHoursPerWeek = 40;
            member.Status = StaffStatus.Active;
            await staff.CreateAsync(member, TestContext.Current.CancellationToken);

            return (member.ItemId, user.UserId);
        });

    private Task<(ProjectTask Task, DateOnly Start)> RoleDemandAsync(TestTenant tenant)
        => _host.InTenantAsync(tenant, async services =>
        {
            var today = DateOnly.FromDateTime(services.GetRequiredService<IClock>().UtcNow);
            var monday = today.AddDays(7 - (((int)today.DayOfWeek + 6) % 7));
            var project = await services.GetRequiredService<ICatalogManager<Project>>().NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            project.Name = "Network refresh";
            project.StartDate = monday;
            project.Currency = "USD";
            project.ManagerUserId = "pm";

            var created = await services.GetRequiredService<IProjectService>().CreateAsync(project, TestContext.Current.CancellationToken);

            Assert.True(created.Succeeded, string.Join(" ", created.Errors));

            var task = await services.GetRequiredService<ICatalogManager<ProjectTask>>().NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            task.ProjectId = created.Value.ItemId;
            task.Title = "Replace the switches";
            task.DurationMinutes = 960;
            task.EstimateMinutes = 960;
            task.WorkRoleId = Technician;

            var added = await services.GetRequiredService<IProjectTaskService>().CreateAsync(task, TestContext.Current.CancellationToken);

            Assert.True(added.Succeeded, string.Join(" ", added.Errors));

            return (added.Value, monday);
        });

    // The administrator the Professional Services recipe's setup made, signed in as the tenant's claims factory makes them.
    private static async Task<ClaimsPrincipal> AdministratorAsync(IServiceProvider services)
    {
        var users = services.GetRequiredService<UserManager<IUser>>();
        var admin = await users.FindByNameAsync(TestSiteLogin.UserName);

        return await services.GetRequiredService<IUserClaimsPrincipalFactory<IUser>>().CreateAsync(admin);
    }
}
