using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Projects;
using CrestApps.OrchardCore.Projects.ChangeOrders;
using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Builders;
using OrchardCore.Environment.Shell.Scope;

namespace CrestApps.OrchardCore.Tests.Projects;

/// <summary>
/// The change orders of a closed or cancelled project: those that wait for a decision go back to draft and their approval
/// requests are withdrawn, nobody is offered to decide one, and an approval that can't be applied is logged.
/// </summary>
public sealed class EndedProjectChangeOrderTests
{
    private const string Account = "acc-1";

    [Theory]
    [InlineData(ProjectStatus.Cancelled, false)]
    [InlineData(ProjectStatus.Cancelled, true)]
    [InlineData(ProjectStatus.Closed, false)]
    [InlineData(ProjectStatus.Closed, true)]
    public async Task EndingAProject_ReturnsWhatWaitsForADecisionToDraft(ProjectStatus ended, bool withTheForm)
    {
        // Arrange: one change order waits, and one was decided already.
        await using var kit = await ProjectsKit.CreateAsync();
        var project = await kit.AddProjectAsync();
        var waiting = await SubmitAsync(kit, project.ItemId, "Extra room");
        var applied = await SubmitAsync(kit, project.ItemId, "Second desk");
        Assert.True((await kit.RunAsync(services => services.GetRequiredService<IChangeOrderService>().ApproveAsync(applied.ItemId, null, "Priya", null, TestContext.Current.CancellationToken))).Succeeded);

        foreach (var status in ended == ProjectStatus.Closed ? new[] { ProjectStatus.Active, ProjectStatus.Completed } : [])
        {
            Assert.True((await MoveAsync(kit, project.ItemId, status)).Succeeded);
        }

        var before = await FindAsync(kit, waiting.ItemId);
        kit.Observer.Events.Clear();

        // Act
        var result = withTheForm
            ? await kit.RunAsync(services => services.GetRequiredService<IProjectService>().UpdateAsync(project.ItemId, _ => Task.CompletedTask, ended, null, TestContext.Current.CancellationToken))
            : await MoveAsync(kit, project.ItemId, ended);

        // Assert
        Assert.True(result.Succeeded, string.Join(" ", result.Errors));
        Assert.Equal(ChangeOrderStatus.Submitted, before.Status);
        var after = await FindAsync(kit, waiting.ItemId);
        Assert.Equal((ChangeOrderStatus.Draft, null, null), (after.Status, after.SubmittedUtc, after.SubmittedByUserId));
        Assert.Equal(ChangeOrderStatus.Applied, (await FindAsync(kit, applied.ItemId)).Status);
        Assert.Equal(["change:Draft"], kit.Observer.Events.Where(text => text.StartsWith("change:", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task ProjectThatGoesOn_KeepsWhatWaitsForADecision()
    {
        // Arrange
        await using var kit = await ProjectsKit.CreateAsync();
        var project = await kit.AddProjectAsync();
        var waiting = await SubmitAsync(kit, project.ItemId, "Extra room");

        // Act
        await MoveAsync(kit, project.ItemId, ProjectStatus.Active);
        await MoveAsync(kit, project.ItemId, ProjectStatus.Completed);

        // Assert
        Assert.Equal(ChangeOrderStatus.Submitted, (await FindAsync(kit, waiting.ItemId)).Status);
    }

    [Theory]
    [InlineData(ProjectStatus.Cancelled, ChangeOrderStatus.Draft, "cancelled")]
    [InlineData(ProjectStatus.Closed, ChangeOrderStatus.Draft, "closed")]
    [InlineData(ProjectStatus.Active, ChangeOrderStatus.Draft, null)]
    [InlineData(ProjectStatus.Closed, ChangeOrderStatus.Applied, null)]
    public async Task ReturnedChangeOrder_CancelsItsPendingRequest(ProjectStatus status, ChangeOrderStatus changeOrderStatus, string reason)
    {
        // Arrange
        var pending = new ApprovalRequest { ItemId = "request-1", SubjectId = "co-1", Status = ApprovalStatus.Pending };
        var requests = new Mock<IApprovalRequestManager>();
        requests.Setup(manager => manager.FindPendingAsync(ProjectsConstants.ApprovalTypes.ChangeOrder, "co-1", null, It.IsAny<CancellationToken>())).ReturnsAsync(pending);
        var reasons = new List<string>();
        var approvals = new Mock<IApprovalService>();
        approvals.Setup(service => service.CancelAsync(pending, It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback((ApprovalRequest _, string text, CancellationToken _) => reasons.Add(text))
            .ReturnsAsync(true);

        // Act
        await new EndedProjectApprovalObserver(approvals.Object, requests.Object, NullLogger<EndedProjectApprovalObserver>.Instance)
            .OnChangeOrderChangedAsync(new Project { ItemId = "project-1", Status = status }, new ChangeOrder { ItemId = "co-1", Status = changeOrderStatus }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(reason is null ? null : $"The project was {reason}.", reasons.SingleOrDefault());
    }

    [Theory]
    [InlineData(ProjectStatus.Closed)]
    [InlineData(ProjectStatus.Cancelled)]
    public async Task ChangeOrderLeftWaitingOnAnEndedProject_IsOfferedToNobody(ProjectStatus ended)
    {
        // Arrange: a project that ended before its change orders went back to draft.
        await using var kit = await ProjectsKit.CreateAsync();
        var project = await kit.AddProjectAsync(item => item.AccountId = Account);
        var waiting = await SubmitAsync(kit, project.ItemId, "Extra room");
        var openBlocker = await BlockerAsync();
        var open = await PortalAsync(kit, portal => portal.FindAsync("customer", project.ItemId, TestContext.Current.CancellationToken));
        await kit.RunAsync(async services =>
        {
            var stored = await services.GetRequiredService<ProjectStore>().FindByIdAsync(project.ItemId, TestContext.Current.CancellationToken);
            stored.Status = ended;
            await services.GetRequiredService<ICatalogManager<Project>>().UpdateAsync(stored, null, TestContext.Current.CancellationToken);

            return true;
        });

        // Act
        var blocker = await BlockerAsync();
        var shown = await PortalAsync(kit, portal => portal.FindAsync("customer", project.ItemId, TestContext.Current.CancellationToken));
        var refused = await PortalAsync(kit, portal => portal.DecideAsync("customer", "Casey Customer", project.ItemId, waiting.ItemId, approve: true, null, TestContext.Current.CancellationToken));

        // Assert
        Assert.Null(openBlocker);
        Assert.Equal((false, true), Assert.Single(open.ChangeOrders.Select(item => (item.WaitingForReview, item.CanDecide))));
        Assert.Contains("closed or cancelled project", blocker, StringComparison.Ordinal);
        Assert.Equal((false, false), Assert.Single(shown.ChangeOrders.Select(item => (item.WaitingForReview, item.CanDecide))));
        Assert.Contains("closed or cancelled", Assert.Single(refused.Errors), StringComparison.Ordinal);

        Task<string> BlockerAsync()
            => kit.RunAsync(services => services.GetRequiredService<IChangeOrderService>().GetDecisionBlockerAsync(waiting, "someone-else", TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(true, "wasn't approved")]
    [InlineData(false, "wasn't rejected")]
    public async Task DecisionThatCantBeApplied_IsLogged(bool approve, string text)
    {
        // Arrange: the change order refuses the decision its approvers made.
        var refused = ProjectResult<ChangeOrder>.Failure("The change orders of a closed or cancelled project can't move.");
        var changeOrders = new Mock<IChangeOrderService>();
        changeOrders.Setup(service => service.ApproveAsync("co-1", "finance", "Finn", "Fine.", It.IsAny<CancellationToken>())).ReturnsAsync(refused);
        changeOrders.Setup(service => service.RejectAsync("co-1", "finance", "Finn", "Fine.", It.IsAny<CancellationToken>())).ReturnsAsync(refused);
        var logger = new RecordingLogger();
        var shellHost = new Mock<IShellHost>();
        await using var services = new ServiceCollection()
            .AddSingleton(changeOrders.Object)
            .AddSingleton<ILogger<ChangeOrderApprovalTypeHandler>>(logger)
            .AddSingleton(shellHost.Object)
            .BuildServiceProvider();
        var shell = new ShellContext { Settings = new ShellSettings { Name = "Default" }, ServiceProvider = services, IsActivated = true };
        shellHost.Setup(host => host.GetScopeAsync(It.IsAny<ShellSettings>())).ReturnsAsync(() => new ShellScope(shell));
        var handler = new ChangeOrderApprovalTypeHandler(null, null, null, null, RecipeRoundTrip.Localizer<ChangeOrderApprovalTypeHandler>());
        var request = new ApprovalRequest
        {
            ItemId = "request-1",
            SubjectId = "co-1",
            Decisions = [new ApprovalDecision { UserId = "finance", UserName = "Finn", Note = "Fine." }],
        };

        // Act
        await new ShellScope(shell).UsingAsync(_ => approve
            ? handler.ApprovedAsync(request, TestContext.Current.CancellationToken)
            : handler.RejectedAsync(request, TestContext.Current.CancellationToken));

        // Assert
        var (level, message) = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Warning, level);
        Assert.Contains(text, message, StringComparison.Ordinal);
        Assert.Contains("request-1", message, StringComparison.Ordinal);
        Assert.Contains("co-1", message, StringComparison.Ordinal);
        Assert.Contains("can't move", message, StringComparison.Ordinal);
    }

    private static Task<ProjectResult<Project>> MoveAsync(ProjectsKit kit, string projectId, ProjectStatus status)
        => kit.RunAsync(services => status == ProjectStatus.Closed
            ? services.GetRequiredService<IProjectService>().CloseAsync(projectId, null, "pm", TestContext.Current.CancellationToken)
            : services.GetRequiredService<IProjectService>().ChangeStatusAsync(projectId, status, "pm", TestContext.Current.CancellationToken));

    private static async Task<ChangeOrder> SubmitAsync(ProjectsKit kit, string projectId, string title)
    {
        var submitted = await kit.RunAsync(async services =>
        {
            var service = services.GetRequiredService<IChangeOrderService>();
            var created = await service.CreateAsync(new ChangeOrder { ProjectId = projectId, Title = title, AmountDelta = 900m }, TestContext.Current.CancellationToken);

            Assert.True(created.Succeeded, string.Join(" ", created.Errors));

            return await service.SubmitAsync(created.Value.ItemId, null, TestContext.Current.CancellationToken);
        });

        Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));

        return submitted.Value;
    }

    private static Task<ChangeOrder> FindAsync(ProjectsKit kit, string changeOrderId)
        => kit.RunAsync(services => services.GetRequiredService<ChangeOrderStore>().FindByIdAsync(changeOrderId, TestContext.Current.CancellationToken).AsTask());

    private static Task<T> PortalAsync<T>(ProjectsKit kit, Func<ProjectPortalService, Task<T>> work)
    {
        var membership = new Mock<IPartyMembershipService>();
        membership.Setup(service => service.GetPartiesAsync("customer", It.IsAny<PartyAccess>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new PartyRef(PartyKinds.Account, Account)]);

        return kit.RunAsync(services => work(new ProjectPortalService(
            services.GetRequiredService<global::YesSql.ISession>(),
            services.GetRequiredService<IProjectService>(),
            services.GetRequiredService<IProjectTaskService>(),
            services.GetRequiredService<IChangeOrderService>(),
            membership.Object,
            RecipeRoundTrip.Localizer<ProjectPortalService>())));
    }

    private sealed class RecordingLogger : ILogger<ChangeOrderApprovalTypeHandler>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public IDisposable BeginScope<TState>(TState state)
            => null;

        public bool IsEnabled(LogLevel logLevel)
            => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter)
            => Entries.Add((logLevel, formatter(state, exception)));
    }
}
