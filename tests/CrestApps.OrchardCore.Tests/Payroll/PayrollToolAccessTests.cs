using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.AI;
using CrestApps.OrchardCore.Payroll.AI.Access;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Tests.AI.Access;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Users;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Payroll;

/// <summary>
/// Who may call the payroll tools: whoever has the permission of the page each one mirrors for the employer, and, for a tool
/// that shows pay, confirmed their password.
/// </summary>
public sealed class PayrollToolAccessTests
{
    private const string OtherEmployerId = "fabrikam";

    [Fact]
    public async Task ComparingAPayRun_NeedsToViewThePayRunsOfItsEmployer()
    {
        // Arrange
        await using var harness = await PayRunTests.CreateHarnessAsync();
        var setup = await PayRunTests.SetUpAsync(harness);

        // Act
        var everyEmployer = await DecideAsync(harness, Viewer(), setup.RunNumber);
        var thisEmployer = await DecideAsync(harness, Viewer(setup.EmployerId), setup.RunNumber);
        var asANumber = await DecideAsync(harness, Viewer(setup.EmployerId), JsonElement.Parse(setup.RunNumber));
        var otherEmployer = await DecideAsync(harness, Viewer(OtherEmployerId), setup.RunNumber);
        var nobody = await DecideAsync(harness, CalendarTestHarness.User("clerk"), setup.RunNumber);
        var missing = await DecideAsync(harness, Viewer(), "999999");
        var unnamed = await DecideAsync(harness, Viewer(), null);

        // Assert
        Assert.True(everyEmployer.IsAllowed);
        Assert.True(thisEmployer.IsAllowed);
        Assert.True(asANumber.IsAllowed);
        Assert.False(otherEmployer.IsAllowed);
        Assert.False(nobody.IsAllowed);
        Assert.False(missing.IsAllowed);
        Assert.Equal(otherEmployer.Reason.Replace($"numbered {setup.RunNumber}.", "numbered 999999.", StringComparison.Ordinal), missing.Reason);
        Assert.False(unnamed.IsAllowed);
        Assert.StartsWith("The run argument is required", unnamed.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ComparingAPayRun_WhoseNumberTwoEmployersShare_NeedsToViewThePayRunsOfBoth()
    {
        // Arrange
        await using var harness = await PayRunTests.CreateHarnessAsync();
        var setup = await PayRunTests.SetUpAsync(harness);

        await harness.RunAsync(async services => await services.GetRequiredService<PayRunStore>().CreateAsync(new PayRun
        {
            ItemId = "fabrikam-run",
            EmployerId = OtherEmployerId,
            Number = setup.RunNumber,
            PayDate = new DateOnly(2026, 11, 20),
        }));

        // Act
        var first = await DecideAsync(harness, Viewer(setup.EmployerId), setup.RunNumber);
        var second = await DecideAsync(harness, Viewer(OtherEmployerId), setup.RunNumber);
        var both = await DecideAsync(harness, Viewer(setup.EmployerId, OtherEmployerId), setup.RunNumber);

        // Assert
        Assert.False(first.IsAllowed);
        Assert.False(second.IsAllowed);
        Assert.True(both.IsAllowed);
    }

    [Fact]
    public async Task AUserWhoMayViewThePayRunsOfOneEmployer_MayPickTheTool()
    {
        // Arrange
        await using var harness = await PayRunTests.CreateHarnessAsync();
        var setup = await PayRunTests.SetUpAsync(harness);

        // Act
        var (viewer, clerk) = await harness.RunAsync(async services =>
        {
            var policy = ActivatorUtilities.CreateInstance<ViewPayRunPolicy>(services);

            return (await policy.CanOfferAsync(Viewer(setup.EmployerId)), await policy.CanOfferAsync(CalendarTestHarness.User("clerk")));
        }, commit: false);

        // Assert
        Assert.True(viewer);
        Assert.False(clerk);
    }

    [Theory]
    [InlineData("listPayRuns", "ViewPayRuns", "employer")]
    [InlineData("getPayRun", "ViewPayRuns", "run")]
    [InlineData("getPayStatement", "ViewPayRuns", "run")]
    [InlineData("payrollPayRunChanges", "ViewPayRuns", "run")]
    [InlineData("listPayProfiles", "ViewPayProfiles", "employer")]
    [InlineData("getPayProfile", "ViewPayProfiles", "employer")]
    [InlineData("createPayRun", "PreparePayRuns", "employer")]
    [InlineData("addPayRunInput", "PreparePayRuns", "run")]
    [InlineData("calculatePayRun", "PreparePayRuns", "run")]
    [InlineData("submitPayRun", "PreparePayRuns", "run")]
    [InlineData("processPayRun", "ProcessPayRuns", "run")]
    [InlineData("cancelPayRun", "PreparePayRuns", "run")]
    [InlineData("deletePayRunInput", "PreparePayRuns", "run")]
    [InlineData("previewPay", "ViewPayProfiles", "employer")]
    public async Task EachTool_NeedsItsPermissionForTheEmployer(string toolName, string permissionName, string argument)
    {
        // Arrange
        await using var harness = await PayRunTests.CreateHarnessAsync();
        var setup = await PayRunTests.SetUpAsync(harness);
        var permission = new Permission(permissionName);
        (string, object)[] arguments = [(argument, argument == "run" ? setup.RunNumber : "Contoso"), ("person", "Lee Park")];

        // Act
        var everyEmployer = await DecideAsync(harness, toolName, CalendarTestHarness.User("clerk", permissionName), arguments);
        var thisEmployer = await DecideAsync(harness, toolName, CalendarTestHarness.User("clerk", PayrollPermissionTemplates.For(permission, setup.EmployerId).Name), arguments);
        var otherEmployer = await DecideAsync(harness, toolName, CalendarTestHarness.User("clerk", PayrollPermissionTemplates.For(permission, OtherEmployerId).Name), arguments);
        var nobody = await DecideAsync(harness, toolName, CalendarTestHarness.User("clerk"), arguments);
        var visitor = await DecideAsync(harness, toolName, new ClaimsPrincipal(new ClaimsIdentity()), arguments);

        // Assert
        Assert.True(everyEmployer.IsAllowed, everyEmployer.Reason);
        Assert.True(thisEmployer.IsAllowed, thisEmployer.Reason);
        Assert.False(otherEmployer.IsAllowed);
        Assert.False(nobody.IsAllowed);
        Assert.False(visitor.IsAllowed);
        Assert.DoesNotContain("Contoso", otherEmployer.Reason.Replace("called 'Contoso'", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("getPayRun", true)]
    [InlineData("getPayStatement", true)]
    [InlineData("payrollPayRunChanges", true)]
    [InlineData("payrollMyPayStatement", true)]
    [InlineData("listPayProfiles", true)]
    [InlineData("getPayProfile", true)]
    [InlineData("calculatePayRun", true)]
    [InlineData("processPayRun", true)]
    [InlineData("cancelPayRun", true)]
    [InlineData("deletePayRunInput", true)]
    [InlineData("previewPay", true)]
    [InlineData("listPayRuns", false)]
    [InlineData("createPayRun", false)]
    [InlineData("addPayRunInput", false)]
    [InlineData("submitPayRun", false)]
    public async Task AToolThatShowsPay_AsksForThePasswordFirst(string toolName, bool asks)
    {
        // Arrange
        var confirmation = new FakeConnectionPasswordConfirmation { Confirmed = false };
        await using var harness = await PayRunTests.CreateHarnessAsync(services => services.AddSingleton<IConnectionPasswordConfirmation>(confirmation));
        var setup = await PayRunTests.SetUpAsync(harness);
        var user = CalendarTestHarness.User("clerk", PayrollPermissions.ViewPayRuns.Name, PayrollPermissions.PreparePayRuns.Name, PayrollPermissions.ProcessPayRuns.Name, PayrollPermissions.ViewPayProfiles.Name, PayrollPermissions.ViewOwnPay.Name);
        (string, object)[] arguments = [("run", setup.RunNumber), ("person", "Lee Park")];

        // Act
        var before = await DecideAsync(harness, toolName, user, arguments);

        confirmation.Confirmed = true;

        var after = await DecideAsync(harness, toolName, user, arguments);

        // Assert
        Assert.Equal(!asks, before.IsAllowed);
        Assert.Equal(asks, before.Reason?.Contains(FakeConnectionPasswordConfirmation.Url, StringComparison.Ordinal) == true);
        Assert.True(after.IsAllowed, after.Reason);
    }

    [Fact]
    public async Task APayStatement_ByItsNumber_NeedsToViewThePayRunsOfItsEmployer()
    {
        // Arrange
        await using var harness = await PayRunTests.CreateHarnessAsync();
        var setup = await PayRunTests.SetUpAsync(harness);

        await harness.RunAsync(async services => await services.GetRequiredService<PayStatementStore>().CreateAsync(new PayStatement
        {
            ItemId = "statement",
            EmployerId = setup.EmployerId,
            StaffMemberId = setup.StaffMemberId,
            Number = "77",
        }));

        // Act
        var viewer = await DecideAsync(harness, GetPayStatementTool.ToolName, Viewer(setup.EmployerId), ("statement", "77"));
        var other = await DecideAsync(harness, GetPayStatementTool.ToolName, Viewer(OtherEmployerId), ("statement", "77"));
        var missing = await DecideAsync(harness, GetPayStatementTool.ToolName, Viewer(OtherEmployerId), ("statement", "78"));
        var unnamed = await DecideAsync(harness, GetPayStatementTool.ToolName, Viewer(setup.EmployerId), ("person", "Lee Park"));

        // Assert
        Assert.True(viewer.IsAllowed, viewer.Reason);
        Assert.False(other.IsAllowed);
        Assert.Equal(missing.Reason.Replace("78", "77", StringComparison.Ordinal), other.Reason);
        Assert.False(unnamed.IsAllowed);
    }

    [Fact]
    public async Task WithoutAnEmployer_TheRefusalSaysToSetOneUp()
    {
        // Arrange
        await using var harness = await PayRunTests.CreateHarnessAsync();

        // Act
        var decision = await DecideAsync(harness, ListPayRunsTool.ToolName, Viewer());

        // Assert
        Assert.False(decision.IsAllowed);
        Assert.StartsWith("No employer is set up on this site yet", decision.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NobodyAddsTheirOwnPay()
    {
        // Arrange
        await using var harness = await PayRunTests.CreateHarnessAsync();
        var setup = await PayRunTests.SetUpAsync(harness);

        await harness.RunAsync(async services =>
        {
            var staff = services.GetRequiredService<IStaffMemberManager>();
            var lee = await staff.FindByIdAsync(setup.StaffMemberId);

            lee.UserId = "lee-user";
            await staff.UpdateAsync(lee);
        });

        // Act
        var own = await DecideAsync(harness, AddPayRunInputTool.ToolName, CalendarTestHarness.User("lee-user", PayrollPermissions.PreparePayRuns.Name), ("run", setup.RunNumber), ("person", "1001"));
        var colleague = await DecideAsync(harness, AddPayRunInputTool.ToolName, CalendarTestHarness.User("clerk", PayrollPermissions.PreparePayRuns.Name), ("run", setup.RunNumber), ("person", "1001"));

        // Assert
        Assert.False(own.IsAllowed);
        Assert.Contains("Lee Park", own.Reason, StringComparison.Ordinal);
        Assert.True(colleague.IsAllowed, colleague.Reason);
    }

    [Fact]
    public async Task NobodyRemovesAnInputOfTheirOwnPay()
    {
        // Arrange
        await using var harness = await PayRunTests.CreateHarnessAsync();
        var setup = await PayRunTests.SetUpAsync(harness);
        var inputId = await harness.RunAsync(async services =>
        {
            var staff = services.GetRequiredService<IStaffMemberManager>();
            var lee = await staff.FindByIdAsync(setup.StaffMemberId);

            lee.UserId = "lee-user";
            await staff.UpdateAsync(lee);

            return Assert.Single(await services.GetRequiredService<IPayRunInputManager>().ListByRunAsync(setup.RunId)).ItemId;
        });

        // Act
        var own = await DecideAsync(harness, DeletePayRunInputTool.ToolName, CalendarTestHarness.User("lee-user", PayrollPermissions.PreparePayRuns.Name), ("run", setup.RunNumber), ("input", inputId));
        var colleague = await DecideAsync(harness, DeletePayRunInputTool.ToolName, CalendarTestHarness.User("clerk", PayrollPermissions.PreparePayRuns.Name), ("run", setup.RunNumber), ("input", inputId));

        // Assert
        Assert.False(own.IsAllowed);
        Assert.True(colleague.IsAllowed, colleague.Reason);
    }

    [Theory]
    [InlineData("voidPayStatement")]
    [InlineData("reissuePayStatementPayment")]
    public async Task TakingPayBack_NeedsToVoidThePayStatementsOfItsEmployer(string toolName)
    {
        // Arrange
        await using var harness = await PayRunTests.CreateHarnessAsync();
        var setup = await PayRunTests.SetUpAsync(harness);

        await harness.RunAsync(async services => await services.GetRequiredService<PayStatementStore>().CreateAsync(new PayStatement
        {
            ItemId = "statement",
            EmployerId = setup.EmployerId,
            StaffMemberId = setup.StaffMemberId,
            Number = "77",
        }));

        ClaimsPrincipal Voider(string employerId)
            => CalendarTestHarness.User("voider", PayrollPermissionTemplates.For(PayrollPermissions.VoidPayStatements, employerId).Name);

        // Act
        var voider = await DecideAsync(harness, toolName, Voider(setup.EmployerId), ("statement", "77"));
        var other = await DecideAsync(harness, toolName, Voider(OtherEmployerId), ("statement", "77"));
        var viewer = await DecideAsync(harness, toolName, Viewer(setup.EmployerId), ("statement", "77"));
        var missing = await DecideAsync(harness, toolName, Voider(OtherEmployerId), ("statement", "78"));
        var unnamed = await DecideAsync(harness, toolName, Voider(setup.EmployerId));

        // Assert
        Assert.True(voider.IsAllowed, voider.Reason);
        Assert.False(other.IsAllowed);
        Assert.False(viewer.IsAllowed);
        Assert.Equal(missing.Reason.Replace("78", "77", StringComparison.Ordinal), other.Reason);
        Assert.False(unnamed.IsAllowed);
    }

    // A user who may view the pay runs of the employers, or of every employer when none is named.
    private static ClaimsPrincipal Viewer(params string[] employerIds)
    {
        var permissions = employerIds
            .Select(employerId => PayrollPermissionTemplates.For(PayrollPermissions.ViewPayRuns, employerId).Name)
            .DefaultIfEmpty(PayrollPermissions.ViewPayRuns.Name)
            .ToArray();

        return CalendarTestHarness.User("viewer", permissions);
    }

    private static Task<AIToolAccessDecision> DecideAsync(CalendarTestHarness harness, ClaimsPrincipal user, object run)
        => DecideAsync(harness, PayRunChangesTool.ToolName, user, ("run", run));

    private static Task<AIToolAccessDecision> DecideAsync(CalendarTestHarness harness, string toolName, ClaimsPrincipal user, params (string Name, object Value)[] arguments)
        => harness.RunAsync(
            services => AIToolAccessTestServices.DecideAsync(toolName, new CallerServices(services, user), arguments.ToDictionary(argument => argument.Name, argument => argument.Value)),
            commit: false);

    // The scope's services, with the caller the rule checks.
    private sealed class CallerServices : IServiceProvider
    {
        private readonly IServiceProvider _services;
        private readonly IUserAccessor _accessor;

        public CallerServices(IServiceProvider services, ClaimsPrincipal user)
        {
            _services = services;
            _accessor = Mock.Of<IUserAccessor>(accessor => accessor.User == user);
        }

        public object GetService(Type serviceType)
            => serviceType == typeof(IUserAccessor) ? _accessor : _services.GetService(serviceType);
    }
}
