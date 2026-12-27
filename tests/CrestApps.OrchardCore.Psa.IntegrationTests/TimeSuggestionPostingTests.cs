using System.Globalization;
using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.AI.Suggestions;
using CrestApps.OrchardCore.AI.Suggestions.Models;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Projects;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Tickets.TimeTracker;
using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.AI.Suggestions;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Psa.IntegrationTests;

/// <summary>
/// Time accepted from an AI suggestion on a real tenant: it is saved as the ticket's and the project task's own time, so
/// it shows in their totals, is charged to the project's agreement, and its period posts, with the ticket's time billed to
/// the ticket's account.
/// </summary>
[Collection(PsaCollection.Name)]
public sealed class TimeSuggestionPostingTests
{
    // The Remote support stage of the Psa recipe, in the Billable and Payable categories.
    private const string RemoteSupport = "y9n478s3xgs0wf68van69ecj8q";
    private const string TicketAccount = "acc-suggested";

    private readonly PsaTestHost _host;

    public TimeSuggestionPostingTests(PsaTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task AcceptedTime_OnATicketAndAProjectTask_Posts_AndShowsInTheirTotals()
    {
        // Arrange: a ticket of an account, and a task of a project under an agreement.
        var tenant = await _host.CreateTenantAsync(
            TimeTrackerConstants.Features.Approvals,
            AgreementsConstants.Features.Agreements,
            InvoicingConstants.Features.Billing,
            ProjectsConstants.Features.Projects,
            AISuggestionsConstants.Feature.Area);
        var agreement = await AgreementUsageUnitsTests.CreateAgreementAsync(_host, tenant, AgreementKinds.BlockHours, new AgreementEntitlement { Id = "hours", Kind = EntitlementKind.Hours, Amount = 600, Period = EntitlementPeriod.Term });
        var ticketId = await TicketAsync(tenant);
        var (projectId, taskId) = await ProjectAsync(tenant, agreement);
        var day = await _host.InTenantAsync(tenant, services => Task.FromResult(services.GetRequiredService<IClock>().UtcNow.Date.AddDays(-1)));

        // Act: the administrator accepts 45 minutes on the ticket and 30 on the task, and the period is approved.
        var (userId, accepted) = await _host.InTenantAsync(tenant, async services =>
        {
            var admin = (User)await services.GetRequiredService<UserManager<IUser>>().FindByNameAsync(PsaTestHost.AdminUserName);
            var principal = await services.GetRequiredService<IUserClaimsPrincipalFactory<IUser>>().CreateAsync(admin);
            var suggestion = new AISuggestion
            {
                ItemId = "suggestion-1",
                Kind = TimeEntrySuggestionKind.KindName,
                Subject = new RecordRef(TimeEntrySuggestionKind.DaySubjectKind, day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                UserId = admin.UserId,
                Result = new JsonObject { ["entries"] = new JsonArray(Entry("Ticket:" + ticketId, day.AddHours(13), 45), Entry(ProjectTime.SourceRefOf(taskId), day.AddHours(15), 30)) },
            };

            return (admin.UserId, await services.GetRequiredService<TimeEntrySuggestionKind>().AcceptAsync(suggestion, principal, null, TestContext.Current.CancellationToken));
        });
        var submitted = await _host.InTenantAsync(tenant, services => services.GetRequiredService<ITimeApprovalService>().SubmitAsync(userId, DateOnly.FromDateTime(day), null, TestContext.Current.CancellationToken));
        Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));
        await _host.InTenantAsync(tenant, services => services.GetRequiredService<ITimeApprovalService>().ApproveAsync(submitted.Approval.ItemId, "manager", null, TestContext.Current.CancellationToken));

        // Assert: both entries were logged, and the period posted.
        Assert.True(accepted.Succeeded, accepted.Error);
        Assert.Equal(2, accepted.Result["createdEntries"].GetValue<int>());
        var approval = await _host.InTenantAsync(tenant, services => services.GetRequiredService<ITimeApprovalService>().FindByIdAsync(submitted.Approval.ItemId, TestContext.Current.CancellationToken));
        Assert.True(approval.Status == TimeApprovalStatus.Posted, $"{approval.Status}: {approval.PostingError}");

        var (entries, ticketMinutes, projectMinutes, items) = await _host.InTenantAsync(tenant, async services =>
        {
            var entries = await services.GetRequiredService<ITimeTrackerService>().ListAsync(new TimeEntryQuery { UserIds = [userId] }, TestContext.Current.CancellationToken);
            var ticket = await services.GetRequiredService<TicketTime>().SummarizeAsync(ticketId, userId, TestContext.Current.CancellationToken);
            var costs = new List<ProjectCost>();

            foreach (var source in services.GetServices<IProjectCostSource>())
            {
                costs.AddRange(await source.GetCostsAsync(new Project { ItemId = projectId, Currency = "USD" }, [taskId], TestContext.Current.CancellationToken));
            }

            var items = await services.GetRequiredService<IBillableItemManager>().GetAllAsync(TestContext.Current.CancellationToken);

            return (entries, ticket.TotalMinutes, costs.Where(cost => cost.TaskId == taskId).Sum(cost => cost.Minutes), items.Where(item => item.SourceType == TimeTrackerConstants.EntryRecordKind).ToList());
        });

        // The ticket's and the project's totals have the time, and the task's time counts against the project's agreement.
        Assert.Equal((45, 30), (ticketMinutes, projectMinutes));
        var onTicket = Assert.Single(entries, entry => entry.Source == TimeTrackerConstants.Sources.Ticket);
        var onTask = Assert.Single(entries, entry => entry.Source == ProjectsConstants.TimeSource);
        Assert.True(onTicket.ChargedTo.IsEmpty);
        Assert.Equal(new RecordRef(AgreementsConstants.RecordKind, agreement.ItemId), onTask.ChargedTo);

        // The ticket's time is billed to its account; the task's is covered by the agreement.
        var item = Assert.Single(items);
        Assert.Equal((onTicket.ItemId, 0.75m, new PartyRef(PartyKinds.Account, TicketAccount)), (item.SourceId, item.Quantity, item.Party));
    }

    private static JsonObject Entry(string subject, DateTime startUtc, int minutes)
        => new()
        {
            ["subject"] = subject,
            ["stage"] = RemoteSupport,
            ["startUtc"] = DateTime.SpecifyKind(startUtc, DateTimeKind.Utc).ToString("O", CultureInfo.InvariantCulture),
            ["endUtc"] = DateTime.SpecifyKind(startUtc.AddMinutes(minutes), DateTimeKind.Utc).ToString("O", CultureInfo.InvariantCulture),
            ["note"] = "Suggested work",
        };

    private Task<string> TicketAsync(PsaTenant tenant)
        => _host.InTenantAsync(tenant, async services =>
        {
            var created = await services.GetRequiredService<ITicketService>().CreateAsync(new TicketCreateRequest { Subject = "Printer offline", Body = "Opened by the time suggestion tests." }, TestContext.Current.CancellationToken);
            Assert.True(created.Succeeded, string.Join("; ", created.Errors));

            created.Ticket.Alter<TicketPart>(part => part.AccountId = TicketAccount);
            await services.GetRequiredService<global::YesSql.ISession>().SaveAsync(created.Ticket);

            return created.Ticket.ContentItemId;
        });

    private Task<(string ProjectId, string TaskId)> ProjectAsync(PsaTenant tenant, Agreement agreement)
        => _host.InTenantAsync(tenant, async services =>
        {
            var project = await services.GetRequiredService<ICatalogManager<Project>>().NewAsync(cancellationToken: TestContext.Current.CancellationToken);
            project.Name = "Office move";
            project.AccountId = agreement.AccountId;
            project.AgreementId = agreement.ItemId;
            project.Currency = "USD";
            project.StartDate = DateOnly.FromDateTime(services.GetRequiredService<IClock>().UtcNow).AddDays(-7);

            var created = await services.GetRequiredService<IProjectService>().CreateAsync(project, TestContext.Current.CancellationToken);
            Assert.True(created.Succeeded, string.Join("; ", created.Errors));

            var task = await services.GetRequiredService<ICatalogManager<ProjectTask>>().NewAsync(cancellationToken: TestContext.Current.CancellationToken);
            task.ProjectId = created.Value.ItemId;
            task.Title = "Move the printers";
            task.DurationMinutes = 60;
            task.EstimateMinutes = 60;

            var added = await services.GetRequiredService<IProjectTaskService>().CreateAsync(task, TestContext.Current.CancellationToken);
            Assert.True(added.Succeeded, string.Join("; ", added.Errors));

            return (created.Value.ItemId, added.Value.ItemId);
        });
}
