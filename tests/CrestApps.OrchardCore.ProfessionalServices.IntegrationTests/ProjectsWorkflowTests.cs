using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Invoicing;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Invoicing.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Approvals;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.BusinessHours.Models;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Projects;
using CrestApps.OrchardCore.Projects.Billing;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Modules;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// Projects on a real tenant set up from the Professional Services recipe: an accepted quote's labor section becomes one project however
/// often it is converted; a fixed-price milestone is on one invoice of its agreement however often it is achieved and
/// billed; a project made from the recipe's template is staffed, its time is charged to its agreement, approved by its
/// manager and counted at cost, its billing milestone becomes billable, and it closes only with a reason while that
/// milestone is not invoiced; and a 2,000-task project is recalculated on the database. These tests run in the tenant's
/// scope and sign no one in, so the Session Policy feature the recipe turns on doesn't apply.
/// </summary>
[Collection(ProfessionalServicesCollection.Name)]
public sealed class ProjectsWorkflowTests
{
    // The Remote support stage and the Technician work role of the Professional Services recipe.
    private const string RemoteSupport = "y9n478s3xgs0wf68van69ecj8q";
    private const string Technician = "wmkhemnw5239y5r6p8nbw6bb25";

    // The Customer onboarding template of the Professional Services recipe.
    private const string OnboardingTemplate = "hhgv1zzn0c9637trmemydk2xe8";

    private static readonly string[] _features =
    [
        ProjectsConstants.Features.Templates,
        ProjectsConstants.Features.Billing,
        TimeTrackerConstants.Features.Approvals,
        InvoicingConstants.Features.Estimates,
    ];

    private readonly ProfessionalServicesTestHost _host;

    public ProjectsWorkflowTests(ProfessionalServicesTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task QuoteConvert_OneProject()
    {
        // Arrange: an accepted quote with a labor section that names no target, so accepting converts nothing.
        var tenant = await _host.CreateTenantAsync(_features);
        var estimateId = await AcceptedQuoteAsync(tenant);

        // Act: twice at the same time, then once more.
        var parallel = await Task.WhenAll(
            _host.InTenantAsync(tenant, services => services.GetRequiredService<IEstimateCommandService>().ConvertSectionAsync(estimateId, "labor", ProjectsConstants.RecordKinds.Project, TestContext.Current.CancellationToken)),
            _host.InTenantAsync(tenant, services => services.GetRequiredService<IEstimateCommandService>().ConvertSectionAsync(estimateId, "labor", ProjectsConstants.RecordKinds.Project, TestContext.Current.CancellationToken)));
        var again = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IEstimateCommandService>().ConvertSectionAsync(estimateId, "labor", ProjectsConstants.RecordKinds.Project, TestContext.Current.CancellationToken));
        var projects = await _host.InTenantAsync(tenant, async services => (await services.GetRequiredService<ICatalogManager<Project>>().GetAllAsync(TestContext.Current.CancellationToken)).Where(project => project.EstimateId == estimateId).ToList());

        // Assert
        var project = Assert.Single(projects);
        var tasks = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IProjectTaskService>().GetForProjectAsync(project.ItemId, TestContext.Current.CancellationToken));

        Assert.All(parallel.Append(again), result => Assert.True(result.Succeeded || result.Errors.Count == 1, string.Join(" ", result.Errors)));
        Assert.Equal(ProjectsConstants.RecordKinds.Project + ":" + project.ItemId, again.Conversion.TargetRef);
        Assert.Equal(("acc-quote", "USD", ProjectStatus.Planning), (project.AccountId, project.Currency, project.Status));
        Assert.Equal(ProjectBillingMethod.FixedPrice, project.BillingMethod);
        Assert.Equal(["Migration design", "Pilot migration"], tasks.Select(task => task.Title));
        Assert.Equal([Technician, Technician], tasks.Select(task => task.WorkRoleId));
        Assert.Equal([720, 1200], tasks.Select(task => task.EstimateMinutes));
        Assert.Equal(32m, project.BudgetLines.Sum(line => line.Hours));
        Assert.Equal(1280m, project.BudgetLines.Sum(line => line.Amount));
    }

    [Fact]
    public async Task QuoteSectionsWithTheSameTitle_BecomeAProjectEach()
    {
        // Arrange: an accepted quote with an installation per site, 40 and 60 hours, under the same title.
        var tenant = await _host.CreateTenantAsync(_features);
        var estimateId = await AcceptedQuoteAsync(tenant,
        [
            new DocumentLine { Id = "north", Kind = DocumentLineKind.Section, Name = "Installation", Quantity = 0m },
            new DocumentLine { Id = "north-work", Kind = DocumentLineKind.Labor, Name = "Install the north site", Quantity = 40m, UnitPrice = 125m },
            new DocumentLine { Id = "south", Kind = DocumentLineKind.Section, Name = "Installation", Quantity = 0m },
            new DocumentLine { Id = "south-work", Kind = DocumentLineKind.Labor, Name = "Install the south site", Quantity = 60m, UnitPrice = 125m },
        ]);

        // Act: each section, the second one twice.
        var made = new List<string>();

        foreach (var section in new[] { "north", "south", "south" })
        {
            var result = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IEstimateCommandService>().ConvertSectionAsync(estimateId, section, ProjectsConstants.RecordKinds.Project, TestContext.Current.CancellationToken));

            Assert.True(result.Succeeded, string.Join(" ", result.Errors));
            made.Add(result.Conversion.TargetRef);
        }

        var projects = await _host.InTenantAsync(tenant, async services => (await services.GetRequiredService<ICatalogManager<Project>>().GetAllAsync(TestContext.Current.CancellationToken)).Where(project => project.EstimateId == estimateId).ToList());

        // Assert
        Assert.Equal([40m, 60m], projects.Select(project => project.BudgetLines.Sum(line => line.Hours)).Order());
        Assert.NotEqual(made[0], made[1]);
        Assert.Equal(made[1], made[2]);
    }

    [Fact]
    public async Task Milestone_IsInvoicedOnce()
    {
        // Arrange: a fixed-price project with a billing milestone its agreement's milestone is due on.
        var tenant = await _host.CreateTenantAsync(_features);
        var (projectId, milestoneId, agreementId) = await FixedPriceProjectAsync(tenant, "acc-ms");

        await _host.InTenantAsync(tenant, services => services.GetRequiredService<IProjectTaskService>().AchieveMilestoneAsync(milestoneId, "pm", TestContext.Current.CancellationToken));

        // Act: achieved again, then marked billable and billed four times at once, and billed once more.
        await _host.InTenantAsync(tenant, services => services.GetRequiredService<IProjectTaskService>().AchieveMilestoneAsync(milestoneId, "pm", TestContext.Current.CancellationToken));
        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ =>
            _host.InTenantAsync(tenant, async services =>
            {
                await services.GetRequiredService<ProjectMilestoneBillingService>().MarkBillableAsync(milestoneId, TestContext.Current.CancellationToken);
                await services.GetRequiredService<IAgreementBillingService>().SyncAsync(agreementId, TestContext.Current.CancellationToken);
            })));
        var last = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IAgreementBillingService>().SyncAsync(agreementId, TestContext.Current.CancellationToken));

        // Assert: one invoice of the agreement with one line, the milestone at its price, and no charge that Projects made
        // on the side.
        var invoice = Assert.Single(await InvoicesAsync(tenant, agreementId));
        var line = Assert.Single(invoice.Lines);
        var milestone = await MilestoneAsync(tenant, agreementId);
        var charge = Assert.Single(last.Billing.Charges);
        var items = await _host.InTenantAsync(tenant, async services => await services.GetRequiredService<IBillableItemManager>().GetAllAsync(TestContext.Current.CancellationToken));

        Assert.True(last.Succeeded, string.Join(" ", last.Errors));
        Assert.Equal((2500m, "acc-ms"), (line.Quantity * line.UnitPrice, invoice.BillTo.Party.Id));
        Assert.Equal((AgreementBillingChargeKind.Milestone, 2500m, invoice.ItemId), (charge.Kind, charge.Amount, charge.InvoiceId));
        Assert.Equal((MilestoneStatus.Billed, invoice.ItemId), (milestone.Status, milestone.BillableItemId));
        Assert.Empty(items);
        Assert.NotNull(projectId);
    }

    [Fact]
    public async Task MilestoneCompletedByMistake_AndMovedBack_IsNotInvoiced()
    {
        // Arrange: a fixed-price project with a billing milestone its agreement's milestone is due on.
        var tenant = await _host.CreateTenantAsync(_features);
        var (_, milestoneId, agreementId) = await FixedPriceProjectAsync(tenant, "acc-reopen");
        Task SetStatusAsync(ProjectTaskStatus status)
            => _host.InTenantAsync(tenant, async services => Assert.True((await services.GetRequiredService<IProjectTaskService>().SetStatusAsync(milestoneId, status, "pm", TestContext.Current.CancellationToken)).Succeeded));
        Task SyncAsync()
            => _host.InTenantAsync(tenant, services => services.GetRequiredService<IAgreementBillingService>().SyncAsync(agreementId, TestContext.Current.CancellationToken));

        // Act: completed while the agreement is suspended, so nothing is invoiced yet, moved back, and the billing run after.
        await ApplyAsync(tenant, agreementId, AgreementAction.Suspend);
        await SetStatusAsync(ProjectTaskStatus.Completed);
        var completed = await MilestoneAsync(tenant, agreementId);
        await SetStatusAsync(ProjectTaskStatus.InProgress);
        var reopened = await MilestoneAsync(tenant, agreementId);
        await ApplyAsync(tenant, agreementId, AgreementAction.Resume);
        await SyncAsync();
        var invoicesAfterReopening = await InvoicesAsync(tenant, agreementId);
        await SetStatusAsync(ProjectTaskStatus.Completed);
        await SyncAsync();
        var invoicesAfterCompleting = await InvoicesAsync(tenant, agreementId);

        // Assert: nothing is invoiced until the milestone is achieved for good, and then once.
        Assert.Equal(MilestoneStatus.Billable, completed.Status);
        Assert.Equal(MilestoneStatus.Pending, reopened.Status);
        Assert.Empty(invoicesAfterReopening);
        Assert.Equal(2500m, Assert.Single(Assert.Single(invoicesAfterCompleting).Lines).UnitPrice);
    }

    [Fact]
    public async Task ProjectTimeWithoutAnAgreement_IsBilledAsItsProjectIs()
    {
        // Arrange: a customer with no agreement, and an hour yesterday on a project of each kind: billed by time, not
        // billed, at a fixed price, and an internal one of no account.
        var tenant = await _host.CreateTenantAsync(_features);
        var technician = await UserAsync(tenant, "tech-billing");
        var day = await _host.InTenantAsync(tenant, services => Task.FromResult(services.GetRequiredService<IClock>().UtcNow.Date.AddDays(-1)));
        var hourly = await LogHourAsync(ProjectBillingMethod.TimeAndMaterials, "acc-hourly", 14);

        await LogHourAsync(ProjectBillingMethod.NonBillable, "acc-hourly", 15);
        await LogHourAsync(ProjectBillingMethod.FixedPrice, "acc-hourly", 16);
        await LogHourAsync(ProjectBillingMethod.TimeAndMaterials, null, 17);

        // An hour on a project itself, as an accepted time suggestion about the project logs it.
        var onProject = await LogHourAsync(ProjectBillingMethod.TimeAndMaterials, "acc-whole", 18, onTask: false);
        var source = await _host.InTenantAsync(tenant, services => Task.FromResult(services.GetRequiredService<IOptions<TimeEntryRecordSourceOptions>>().Value.SourceOf(new RecordRef(ProjectsConstants.RecordKinds.Project, "any"))));

        // Act
        var submitted = await _host.InTenantAsync(tenant, services => services.GetRequiredService<ITimeApprovalService>().SubmitAsync(technician.UserId, DateOnly.FromDateTime(day), null, TestContext.Current.CancellationToken));
        var approved = await _host.InTenantAsync(tenant, services => services.GetRequiredService<ITimeApprovalService>().ApproveAsync(submitted.Approval.ItemId, "manager", null, TestContext.Current.CancellationToken));
        var approval = await _host.InTenantAsync(tenant, services => services.GetRequiredService<ITimeApprovalService>().FindAsync(technician.UserId, submitted.Approval.PeriodStart, TestContext.Current.CancellationToken));
        var items = await _host.InTenantAsync(tenant, async services => (await services.GetRequiredService<IBillableItemManager>().GetAllAsync(TestContext.Current.CancellationToken)).ToList());

        // Assert: the period is posted, and only the hours billed by time are charged, to their project's account.
        Assert.True(approved.Succeeded, string.Join(" ", approved.Errors));
        Assert.True(approval.Status == TimeApprovalStatus.Posted, approval.PostingError);

        Assert.Equal(ProjectsConstants.TimeSource, source);
        Assert.Equal([(hourly, 1m, "acc-hourly"), (onProject, 1m, "acc-whole")], items.Select(item => (item.SourceId, item.Quantity, item.Party.Id)).OrderBy(item => item.Item3, StringComparer.Ordinal));

        async Task<string> LogHourAsync(ProjectBillingMethod method, string accountId, int hour, bool onTask = true)
            => await _host.InTenantAsync(tenant, async services =>
            {
                var project = await services.GetRequiredService<ICatalogManager<Project>>().NewAsync(cancellationToken: TestContext.Current.CancellationToken);

                project.Name = $"{method} {accountId}";
                project.AccountId = accountId;
                project.BillingMethod = method;
                project.Currency = "USD";
                project.StartDate = DateOnly.FromDateTime(day);

                var created = await services.GetRequiredService<IProjectService>().CreateAsync(project, TestContext.Current.CancellationToken);

                Assert.True(created.Succeeded, string.Join(" ", created.Errors));

                var task = await services.GetRequiredService<ICatalogManager<ProjectTask>>().NewAsync(cancellationToken: TestContext.Current.CancellationToken);

                task.ProjectId = created.Value.ItemId;
                task.Title = "Work";
                task.DurationMinutes = 60;

                var added = await services.GetRequiredService<IProjectTaskService>().CreateAsync(task, TestContext.Current.CancellationToken);

                Assert.True(added.Succeeded, string.Join(" ", added.Errors));

                var logged = await services.GetRequiredService<ITimeTrackerService>().AddAsync(new TimeEntry
                {
                    UserId = technician.UserId,
                    UserName = technician.UserName,
                    StageId = RemoteSupport,
                    WorkRoleId = Technician,
                    StartUtc = DateTime.SpecifyKind(day.AddHours(hour), DateTimeKind.Utc),
                    EndUtc = DateTime.SpecifyKind(day.AddHours(hour + 1), DateTimeKind.Utc),
                    Source = ProjectsConstants.TimeSource,
                    SourceRef = onTask ? ProjectTime.SourceRefOf(added.Value.ItemId) : ProjectTime.SourceRefOfProject(created.Value.ItemId),
                }, technician.UserName, "Work.", TestContext.Current.CancellationToken);

                Assert.True(logged.Succeeded, string.Join(" ", logged.Errors));

                return logged.Entry.ItemId;
            });
    }

    [Fact]
    public async Task TemplateProject_TimeAtCost_MilestoneBillable_ClosedWithReason()
    {
        // Arrange: a project manager and a technician, and an agreement of the account.
        var tenant = await _host.CreateTenantAsync(_features);
        var manager = await UserAsync(tenant, "pm-w5");
        var technician = await UserAsync(tenant, "tech-w5");
        var agreementId = await AgreementAsync(tenant, "acc-w5", milestoneDueOn: null);

        // Act 1: the project is made from the recipe's Customer onboarding template and staffed.
        var project = await _host.InTenantAsync(tenant, async services =>
        {
            var created = await services.GetRequiredService<ICatalogManager<Project>>().NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            created.Name = "Contoso onboarding";
            created.AccountId = "acc-w5";
            created.AgreementId = agreementId;
            created.Currency = "USD";
            created.ManagerUserId = manager.UserId;
            created.Team = [new ProjectMember { UserId = technician.UserId, WorkRoleId = Technician }];
            created.StartDate = DateOnly.FromDateTime(services.GetRequiredService<IClock>().UtcNow).AddDays(-7);

            var result = await services.GetRequiredService<IProjectTemplateService>().CreateProjectAsync(OnboardingTemplate, created, TestContext.Current.CancellationToken);

            Assert.True(result.Succeeded, string.Join(" ", result.Errors));

            return result.Value;
        });
        var tasks = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IProjectTaskService>().GetForProjectAsync(project.ItemId, TestContext.Current.CancellationToken));
        var audit = tasks.Single(task => task.Title == "Site and asset audit");
        var live = tasks.Single(task => task.Title == "Customer live");

        // The agreement's milestone is due on the project's go-live milestone.
        await _host.InTenantAsync(tenant, async services =>
        {
            var agreements = services.GetRequiredService<IAgreementManager>();
            var agreement = await agreements.FindByIdAsync(agreementId, TestContext.Current.CancellationToken);

            agreement.Milestones = [new AgreementMilestone { Id = "ms-live", Name = "Go-live", Amount = 4000m, DueOn = ProjectTime.SourceRefOf(live.ItemId) }];
            await agreements.UpdateAsync(agreement, null, TestContext.Current.CancellationToken);
        });

        // Act 2: the project starts; the technician logs two hours on the audit yesterday; the period is approved.
        await ChangeStatusAsync(tenant, project.ItemId, ProjectStatus.Active);

        var day = await _host.InTenantAsync(tenant, services => Task.FromResult(services.GetRequiredService<IClock>().UtcNow.Date.AddDays(-1)));
        var entry = await _host.InTenantAsync(tenant, async services =>
        {
            var added = await services.GetRequiredService<ITimeTrackerService>().AddAsync(new TimeEntry
            {
                UserId = technician.UserId,
                UserName = technician.UserName,
                StageId = RemoteSupport,
                WorkRoleId = Technician,
                StartUtc = DateTime.SpecifyKind(day.AddHours(14), DateTimeKind.Utc),
                EndUtc = DateTime.SpecifyKind(day.AddHours(16), DateTimeKind.Utc),
                Source = ProjectsConstants.TimeSource,
                SourceRef = ProjectTime.SourceRefOf(audit.ItemId),
            }, "tech-w5", "Audit.", TestContext.Current.CancellationToken);

            Assert.True(added.Succeeded, string.Join(" ", added.Errors));

            return added.Entry;
        });
        var submitted = await _host.InTenantAsync(tenant, services => services.GetRequiredService<ITimeApprovalService>().SubmitAsync(technician.UserId, DateOnly.FromDateTime(day), null, TestContext.Current.CancellationToken));
        var approvers = await _host.InTenantAsync(tenant, async services =>
        {
            var request = await services.GetRequiredService<IApprovalRequestManager>().FindByIdAsync(submitted.Approval.ApprovalRequestId, TestContext.Current.CancellationToken);

            return request is null ? [] : await services.GetRequiredService<IApprovalService>().GetApproverUserIdsAsync(request, TestContext.Current.CancellationToken);
        });
        var approved = await _host.InTenantAsync(tenant, services => services.GetRequiredService<ITimeApprovalService>().ApproveAsync(submitted.Approval.ItemId, manager.UserName, "Fine.", TestContext.Current.CancellationToken));
        var budget = await _host.InTenantAsync(tenant, async services => await services.GetRequiredService<IProjectBudgetService>().GetSummaryAsync(await services.GetRequiredService<IProjectService>().FindAsync(project.ItemId, TestContext.Current.CancellationToken), TestContext.Current.CancellationToken));

        // Act 3: the work is done and the go-live milestone achieved while the agreement is suspended, so Agreement Billing
        // invoices nothing of it yet; the project completes and is closed.
        await ApplyAsync(tenant, agreementId, AgreementAction.Suspend);

        foreach (var task in tasks.Where(task => !task.IsMilestone))
        {
            await _host.InTenantAsync(tenant, services => services.GetRequiredService<IProjectTaskService>().SetStatusAsync(task.ItemId, ProjectTaskStatus.Completed, "pm-w5", TestContext.Current.CancellationToken));
        }

        foreach (var milestone in tasks.Where(task => task.IsMilestone))
        {
            await _host.InTenantAsync(tenant, services => services.GetRequiredService<IProjectTaskService>().AchieveMilestoneAsync(milestone.ItemId, "pm-w5", TestContext.Current.CancellationToken));
        }

        await _host.InTenantAsync(tenant, services => services.GetRequiredService<ProjectMilestoneBillingService>().MarkBillableAsync(live.ItemId, TestContext.Current.CancellationToken));
        await ChangeStatusAsync(tenant, project.ItemId, ProjectStatus.Completed);

        var refused = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IProjectService>().CloseAsync(project.ItemId, null, "pm-w5", TestContext.Current.CancellationToken));
        var closed = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IProjectService>().CloseAsync(project.ItemId, "The go-live invoice goes out with the month-end run.", "pm-w5", TestContext.Current.CancellationToken));
        var stored = await _host.InTenantAsync(tenant, services => services.GetRequiredService<ITimeTrackerService>().FindAsync(entry.ItemId, TestContext.Current.CancellationToken));
        var waiting = await MilestoneAsync(tenant, agreementId);
        var invoicesBefore = await InvoicesAsync(tenant, agreementId);

        // Act 4: once the agreement is in force again, its milestone is invoiced.
        await ApplyAsync(tenant, agreementId, AgreementAction.Resume);

        var billed = await MilestoneAsync(tenant, agreementId);
        var invoicesAfter = await InvoicesAsync(tenant, agreementId);

        // Assert
        Assert.Equal(6, tasks.Count);
        Assert.All(tasks, task => Assert.NotNull(task.StartUtc));
        Assert.Equal(new RecordRef(AgreementsConstants.RecordKind, agreementId), stored.ChargedTo);
        Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));
        Assert.Contains(manager.UserId, approvers);
        Assert.True(approved.Succeeded, string.Join(" ", approved.Errors));
        Assert.Equal(120, budget.ActualMinutes);
        Assert.True(budget.PlannedHours == 44m, $"Planned {budget.PlannedHours} hours.");
        Assert.Equal(budget.Costs.Sum(cost => cost.Amount), budget.ActualAmount);
        Assert.Equal(MilestoneStatus.Billable, waiting.Status);
        Assert.Empty(invoicesBefore);
        Assert.Equal(MilestoneStatus.Billed, billed.Status);
        Assert.Equal(4000m, Assert.Single(Assert.Single(invoicesAfter).Lines).UnitPrice);
        Assert.False(refused.Succeeded);
        Assert.Contains(refused.Errors, error => error.Contains("invoice", StringComparison.OrdinalIgnoreCase));
        Assert.True(closed.Succeeded, string.Join(" ", closed.Errors));
        Assert.Equal((ProjectStatus.Closed, "The go-live invoice goes out with the month-end run."), (closed.Value.Status, closed.Value.CloseOverrideReason));
        Assert.Contains(ProjectsConstants.CloseBlockers.UnbilledItems, closed.Value.OverriddenBlockers);
    }

    [Fact]
    public async Task Recalculate_2000Tasks_OnTheDatabase()
    {
        // Arrange: the golden 2,000-task network (tests/fixtures/psa/projects/networks/20-large-2000-tasks.json) as a
        // project's tasks, saved as they are.
        var tenant = await _host.CreateTenantAsync();
        var network = LargeNetwork();
        var projectId = await _host.InTenantAsync(tenant, async services =>
        {
            var project = await services.GetRequiredService<ICatalogManager<Project>>().NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            project.Name = "Large network";
            project.StartDate = network.Start;

            var result = await services.GetRequiredService<IProjectService>().CreateAsync(project, TestContext.Current.CancellationToken);

            Assert.True(result.Succeeded, string.Join(" ", result.Errors));

            return result.Value.ItemId;
        });

        await _host.InTenantAsync(tenant, async services =>
        {
            var tasks = services.GetRequiredService<ICatalogManager<ProjectTask>>();
            var order = 0;

            foreach (var item in network.Tasks)
            {
                var task = await tasks.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

                task.ItemId = item.Id;
                task.ProjectId = projectId;
                task.Number = item.Id;
                task.Title = item.Id;
                task.Order = ++order;
                task.DurationMinutes = item.Minutes;
                task.Dependencies = [.. item.Links];
                await tasks.CreateAsync(task, TestContext.Current.CancellationToken);
            }
        });

        // Act: the first recalculation writes every task; the second, after a change, writes the ones that moved.
        var first = Stopwatch.StartNew();
        var initial = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IProjectScheduleService>().RecalculateAsync(projectId, TestContext.Current.CancellationToken));
        first.Stop();

        var unchanged = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IProjectScheduleService>().RecalculateAsync(projectId, TestContext.Current.CancellationToken));
        var critical = await _host.InTenantAsync(tenant, async services => (await services.GetRequiredService<IProjectTaskService>().GetForProjectAsync(projectId, TestContext.Current.CancellationToken)).Count(task => task.Critical));

        // The first task slips a day, which moves most of the network.
        await _host.InTenantAsync(tenant, async services =>
        {
            var tasks = services.GetRequiredService<ICatalogManager<ProjectTask>>();
            var slipped = await tasks.FindByIdAsync(network.Tasks[0].Id, TestContext.Current.CancellationToken);

            slipped.DurationMinutes += 480;
            await tasks.UpdateAsync(slipped, null, TestContext.Current.CancellationToken);
        });

        var slip = Stopwatch.StartNew();
        var moved = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IProjectScheduleService>().RecalculateAsync(projectId, TestContext.Current.CancellationToken));
        slip.Stop();

        // Assert: nothing changes the second time, and the critical tasks are the golden network's.
        Assert.True(initial.Succeeded, initial.Error);
        Assert.Equal(2000, initial.ChangedTasks);
        Assert.Equal(0, unchanged.ChangedTasks);
        Assert.True(moved.ChangedTasks > 0);
        TestContext.Current.SendDiagnosticMessage($"Recalculating 2,000 tasks on {TestDatabase.Provider}: {first.ElapsedMilliseconds} ms the first time (every task written); {slip.ElapsedMilliseconds} ms after the first task slipped ({moved.ChangedTasks} tasks written).");
        Assert.Equal(network.Critical, critical);
    }

    [Fact]
    public async Task ChangeOrders_ApprovedAtOnce_EachAddsItsLineOnce()
    {
        // Arrange: a project with three submitted change orders.
        var tenant = await _host.CreateTenantAsync();
        var projectId = await _host.InTenantAsync(tenant, async services =>
        {
            var project = await services.GetRequiredService<ICatalogManager<Project>>().NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            project.Name = "Office move";
            project.StartDate = new DateOnly(2027, 1, 4);
            project.Currency = "USD";
            project.BudgetLines = [new ProjectBudgetLine { Category = ProjectCostCategory.Labor, Hours = 10, Amount = 900 }];

            var result = await services.GetRequiredService<IProjectService>().CreateAsync(project, TestContext.Current.CancellationToken);

            Assert.True(result.Succeeded, string.Join(" ", result.Errors));

            return result.Value.ItemId;
        });
        var changeOrderIds = new List<string>();

        foreach (var amount in new[] { 100m, 200m, 300m })
        {
            changeOrderIds.Add(await _host.InTenantAsync(tenant, async services =>
            {
                var changeOrders = services.GetRequiredService<IChangeOrderService>();
                var changeOrder = await services.GetRequiredService<ICatalogManager<ChangeOrder>>().NewAsync(cancellationToken: TestContext.Current.CancellationToken);

                changeOrder.ProjectId = projectId;
                changeOrder.Title = $"Extra {amount}";
                changeOrder.Category = ProjectCostCategory.Labor;
                changeOrder.EffortDeltaMinutes = 60;
                changeOrder.AmountDelta = amount;

                var created = await changeOrders.CreateAsync(changeOrder, TestContext.Current.CancellationToken);

                Assert.True(created.Succeeded, string.Join(" ", created.Errors));

                return created.Value.ItemId;
            }));
        }

        foreach (var changeOrderId in changeOrderIds)
        {
            await _host.InTenantAsync(tenant, async services =>
            {
                var submitted = await services.GetRequiredService<IChangeOrderService>().SubmitAsync(changeOrderId, null, TestContext.Current.CancellationToken);

                Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));
            });
        }

        // Act: every change order approved at the same moment, twice, each unit of work reading the project first as the
        // page does.
        var approvals = await Task.WhenAll(changeOrderIds.Concat(changeOrderIds).Select(changeOrderId => Task.Run(() => _host.InTenantAsync(tenant, async services =>
        {
            await services.GetRequiredService<IProjectService>().FindAsync(projectId, TestContext.Current.CancellationToken);

            return await services.GetRequiredService<IChangeOrderService>().ApproveAsync(changeOrderId, null, "sponsor", null, TestContext.Current.CancellationToken);
        }), TestContext.Current.CancellationToken)));
        var stored = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IProjectService>().FindAsync(projectId, TestContext.Current.CancellationToken));

        // Assert: each change order's line is on the budget once.
        Assert.All(approvals, approval => Assert.True(approval.Succeeded, string.Join(" ", approval.Errors)));
        Assert.Equal(changeOrderIds.Order(StringComparer.Ordinal), stored.BudgetLines.Where(line => line.ChangeOrderId is not null).Select(line => line.ChangeOrderId).Order(StringComparer.Ordinal));
        Assert.Equal(1500m, stored.BudgetLines.Sum(line => line.Amount));
    }

    [Fact]
    public async Task ChangeOrderUnderAnApprovalPolicy_IsDecidedByItsApprovers_AndWithdrawnToADraft()
    {
        // Arrange: change orders need an approval, and a project manager asks for one.
        var cancellationToken = TestContext.Current.CancellationToken;
        var tenant = await _host.CreateTenantAsync([.. _features, ApprovalsConstants.Features.Approvals]);
        var requester = await UserAsync(tenant, "pm-change");
        var approver = await UserAsync(tenant, "finance-change");

        await _host.InTenantAsync(tenant, async services =>
        {
            var policies = services.GetRequiredService<INamedCatalogManager<ApprovalPolicy>>();
            var policy = await policies.NewAsync(cancellationToken: cancellationToken);

            policy.Name = "ChangeOrders";
            policy.Title = "Change orders";
            policy.Type = ProjectsConstants.ApprovalTypes.ChangeOrder;
            policy.RequiredApprovals = 1;
            policy.Approvers = [new ApproverRule { Kind = ApproverRuleKinds.Users, Value = approver.UserId }];
            await policies.CreateAsync(policy, cancellationToken);
        });

        var changeOrderId = await _host.InTenantAsync(tenant, async services =>
        {
            var project = await services.GetRequiredService<ICatalogManager<Project>>().NewAsync(cancellationToken: cancellationToken);

            project.Name = "Network upgrade";
            project.StartDate = new DateOnly(2027, 1, 4);
            project.Currency = "USD";

            var created = await services.GetRequiredService<IProjectService>().CreateAsync(project, cancellationToken);
            var changeOrder = await services.GetRequiredService<ICatalogManager<ChangeOrder>>().NewAsync(cancellationToken: cancellationToken);

            changeOrder.ProjectId = created.Value.ItemId;
            changeOrder.Title = "Extra room";
            changeOrder.AmountDelta = 900m;

            var added = await services.GetRequiredService<IChangeOrderService>().CreateAsync(changeOrder, cancellationToken);

            Assert.True(added.Succeeded, string.Join(" ", added.Errors));

            return added.Value.ItemId;
        });

        // Act 1: it is submitted, someone tries to decide it elsewhere, and its request is withdrawn.
        await SubmitAsync();
        var elsewhere = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IChangeOrderService>().ApproveAsync(changeOrderId, null, "customer", null, cancellationToken));
        var withdrawn = await _host.InTenantAsync(tenant, async services => await services.GetRequiredService<IApprovalService>().CancelAsync(await PendingAsync(services), "Not yet.", cancellationToken));
        var afterWithdrawal = await StatusAsync();

        // Act 2: it is submitted again, and its approver approves the request.
        await SubmitAsync();
        var decided = await _host.InTenantAsync(tenant, async services => await services.GetRequiredService<IApprovalService>().DecideAsync(await PendingAsync(services), await PrincipalAsync(services, approver), ApprovalDecisionKind.Approve, null, cancellationToken));
        var afterDecision = await StatusAsync();

        // Assert
        Assert.False(elsewhere.Succeeded);
        Assert.True(withdrawn);
        Assert.Equal(ChangeOrderStatus.Draft, afterWithdrawal);
        Assert.True(decided.Succeeded, string.Join(" ", decided.Errors));
        Assert.Equal(ChangeOrderStatus.Applied, afterDecision);

        Task SubmitAsync()
            => _host.InTenantAsync(tenant, async services =>
            {
                var submitted = await services.GetRequiredService<IChangeOrderService>().SubmitAsync(changeOrderId, await PrincipalAsync(services, requester), cancellationToken);

                Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));
            });

        Task<ChangeOrderStatus> StatusAsync()
            => _host.InTenantAsync(tenant, async services => (await services.GetRequiredService<ICatalogManager<ChangeOrder>>().FindByIdAsync(changeOrderId, cancellationToken)).Status);

        async Task<ApprovalRequest> PendingAsync(IServiceProvider services)
        {
            var pending = await services.GetRequiredService<IApprovalRequestManager>().FindPendingAsync(ProjectsConstants.ApprovalTypes.ChangeOrder, changeOrderId, cancellationToken: cancellationToken);

            Assert.NotNull(pending);

            return pending;
        }

        static async Task<System.Security.Claims.ClaimsPrincipal> PrincipalAsync(IServiceProvider services, User user)
            => await services.GetRequiredService<IUserClaimsPrincipalFactory<IUser>>().CreateAsync(user);
    }

    private Task ChangeStatusAsync(TestTenant tenant, string projectId, ProjectStatus status)
        => _host.InTenantAsync(tenant, async services =>
        {
            var result = await services.GetRequiredService<IProjectService>().ChangeStatusAsync(projectId, status, "pm", TestContext.Current.CancellationToken);

            Assert.True(result.Succeeded, string.Join(" ", result.Errors));
        });

    private Task<User> UserAsync(TestTenant tenant, string userName)
        => _host.InTenantAsync(tenant, async services =>
        {
            var users = services.GetRequiredService<UserManager<IUser>>();
            var created = await users.CreateAsync(new User { UserName = userName, Email = userName + "@example.com", EmailConfirmed = true, RoleNames = ["Administrator"] }, TestSiteLogin.Password);

            Assert.True(created.Succeeded, string.Join(" ", created.Errors.Select(error => error.Description)));

            return (User)await users.FindByNameAsync(userName);
        });

    private Task<string> AgreementAsync(TestTenant tenant, string accountId, string milestoneDueOn)
        => _host.InTenantAsync(tenant, async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var agreement = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
            var today = DateOnly.FromDateTime(services.GetRequiredService<IClock>().UtcNow);

            agreement.Name = "Fixed price " + accountId;
            agreement.AccountId = accountId;
            agreement.Kind = AgreementKinds.FixedPrice;
            agreement.Currency = "USD";
            agreement.TimeZoneId = "UTC";
            agreement.Status = AgreementStatus.Active;
            agreement.StartDate = today.AddDays(-30);
            agreement.Milestones = milestoneDueOn is null ? [] : [new AgreementMilestone { Id = "ms-golive", Name = "Go-live", Amount = 2500m, DueOn = milestoneDueOn }];
            await manager.CreateAsync(agreement, TestContext.Current.CancellationToken);

            return agreement.ItemId;
        });

    private async Task<(string ProjectId, string MilestoneId, string AgreementId)> FixedPriceProjectAsync(TestTenant tenant, string accountId)
    {
        var milestoneId = "go-live-" + Guid.NewGuid().ToString("n")[..8];
        var agreementId = await AgreementAsync(tenant, accountId, ProjectTime.SourceRefOf(milestoneId));
        var projectId = await _host.InTenantAsync(tenant, async services =>
        {
            var project = await services.GetRequiredService<ICatalogManager<Project>>().NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            project.Name = "Fixed price rollout";
            project.AccountId = accountId;
            project.AgreementId = agreementId;
            project.BillingMethod = ProjectBillingMethod.FixedPrice;
            project.Currency = "USD";
            project.StartDate = DateOnly.FromDateTime(services.GetRequiredService<IClock>().UtcNow);

            var created = await services.GetRequiredService<IProjectService>().CreateAsync(project, TestContext.Current.CancellationToken);
            var milestone = await services.GetRequiredService<ICatalogManager<ProjectTask>>().NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            milestone.ItemId = milestoneId;
            milestone.ProjectId = created.Value.ItemId;
            milestone.Title = "Go-live";
            milestone.DurationMinutes = 0;
            milestone.BillingTrigger = true;

            var task = await services.GetRequiredService<IProjectTaskService>().CreateAsync(milestone, TestContext.Current.CancellationToken);

            Assert.True(task.Succeeded, string.Join(" ", task.Errors));

            return created.Value.ItemId;
        });

        return (projectId, milestoneId, agreementId);
    }

    // Suspends the agreement or puts it in force again. Agreement Billing hears of it before this returns.
    private Task ApplyAsync(TestTenant tenant, string agreementId, AgreementAction action)
        => _host.InTenantAsync(tenant, async services =>
        {
            var result = await services.GetRequiredService<IAgreementLifecycleService>().ApplyAsync(agreementId, action, TestContext.Current.CancellationToken);

            Assert.True(result.Succeeded, string.Join(" ", result.Errors));
        });

    // The agreement's only milestone, as it is stored.
    private Task<AgreementMilestone> MilestoneAsync(TestTenant tenant, string agreementId)
        => _host.InTenantAsync(tenant, async services => Assert.Single((await services.GetRequiredService<IAgreementManager>().FindByIdAsync(agreementId, TestContext.Current.CancellationToken)).Milestones));

    // The invoices Agreement Billing made of the agreement.
    private Task<List<Invoice>> InvoicesAsync(TestTenant tenant, string agreementId)
        => _host.InTenantAsync(tenant, async services => (await services.GetRequiredService<IInvoiceManager>().PageAsync(1, 50, new InvoiceQuery(), TestContext.Current.CancellationToken)).Entries
            .Where(invoice => invoice.SourceType == AgreementInvoicingConstants.InvoiceSourceType && invoice.SourceId == agreementId)
            .ToList());

    // An accepted quote for acc-quote with hardware and a labor section "labor": 12 h of design and 20 h of migration
    // by a technician, at a cost of 40.00 an hour.
    private async Task<string> AcceptedQuoteAsync(TestTenant tenant, IList<DocumentLine> lines = null)
    {
        var estimateId = await _host.InTenantAsync(tenant, async services =>
        {
            var manager = services.GetRequiredService<IEstimateManager>();
            var estimate = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            estimate.Currency = "USD";
            estimate.BillTo = new DocumentParty { Party = new PartyRef(PartyKinds.Account, "acc-quote"), Contact = new() { Name = "Fabrikam Ltd." } };
            estimate.Lines = lines ??
            [
                new DocumentLine { Id = "fw", Kind = DocumentLineKind.Item, Name = "Firewall", Quantity = 1m, UnitPrice = 900m },
                new DocumentLine { Id = "labor", Kind = DocumentLineKind.Section, Name = "Migration services", Quantity = 0m },
                new DocumentLine { Id = "design", Kind = DocumentLineKind.Labor, Name = "Migration design", Quantity = 12m, UnitPrice = 125m, EstimateOptions = new EstimateLineOptions { WorkRoleId = Technician, UnitCost = 40m } },
                new DocumentLine { Id = "pilot", Kind = DocumentLineKind.Labor, Name = "Pilot migration", Quantity = 20m, UnitPrice = 125m, EstimateOptions = new EstimateLineOptions { WorkRoleId = Technician, UnitCost = 40m } },
            ];

            await manager.CreateAsync(estimate, TestContext.Current.CancellationToken);

            return estimate.ItemId;
        });

        var sent = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IEstimateCommandService>().SendAsync(estimateId, TestContext.Current.CancellationToken));
        Assert.True(sent.Succeeded, string.Join(" ", sent.Errors));

        var accepted = await _host.InTenantAsync(tenant, async services => await services.GetRequiredService<IEstimateCommandService>().AcceptAsync(estimateId, new EstimateAcceptanceRequest
        {
            Name = "Pat Doe",
            IpAddress = "203.0.113.9",
            Today = DateOnly.FromDateTime(services.GetRequiredService<IClock>().UtcNow),
        }, TestContext.Current.CancellationToken));
        Assert.True(accepted.Succeeded, string.Join(" ", accepted.Errors));

        return estimateId;
    }

    // Reads the golden 2,000-task network: its start, its tasks and links, and how many of its tasks are critical.
    private static (DateOnly Start, List<(string Id, int Minutes, List<ProjectTaskDependency> Links)> Tasks, int Critical) LargeNetwork()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "tests", "fixtures", "psa", "projects", "networks", "20-large-2000-tasks.json")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);

        var item = (JsonNode.Parse(File.ReadAllText(Path.Combine(directory.FullName, "tests", "fixtures", "psa", "projects", "networks", "20-large-2000-tasks.json")))!["cases"] as JsonArray)![0]!;
        var input = item["input"]!;

        // The project calendar here is the site's (Monday to Friday, 09:00 to 17:00) without the fixture's holidays or
        // pins, so only the network's links are kept and the critical count is worked out by the same rules below.
        var tasks = ((JsonArray)input["tasks"]!).Select(task => (
            (string)task!["id"],
            (int)task["minutes"]!,
            ((task["dependsOn"] as JsonArray) ?? []).Select(link => new ProjectTaskDependency
            {
                PredecessorTaskId = (string)link!["task"],
                Type = (string)link["type"] switch
                {
                    "SS" => ProjectDependencyType.StartToStart,
                    "FF" => ProjectDependencyType.FinishToFinish,
                    "SF" => ProjectDependencyType.StartToFinish,
                    _ => ProjectDependencyType.FinishToStart,
                },
                LagMinutes = (int?)link["lagMinutes"] ?? 0,
            }).ToList())).ToList();
        var network = new ScheduleNetwork
        {
            ProjectStart = DateOnly.ParseExact((string)input["projectStart"]!, "yyyy-MM-dd", CultureInfo.InvariantCulture),
            Calendar = HoursSchedule.OfficeWeek("UTC"),
            Tasks = [.. tasks.Select(task => new ScheduleTask { Id = task.Item1, Minutes = task.Item2, DependsOn = [.. task.Item3.Select(link => new ScheduleLink(link.PredecessorTaskId, link.Type, link.LagMinutes))] })],
        };
        var critical = new CrestApps.OrchardCore.Projects.Core.Scheduling.ProjectScheduler().Schedule(network).Tasks.Count(task => task.Critical);

        return (network.ProjectStart, tasks, critical);
    }
}
