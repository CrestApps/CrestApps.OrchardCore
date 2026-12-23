using System.Security.Claims;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Agreements.Invoicing;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Invoicing.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Proposals;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Timeline;
using CrestApps.OrchardCore.Timeline.Models;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Notifications;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Agreements.IntegrationTests;

/// <summary>
/// The workflows of the shipped Contract to cash recipe on a real tenant, without its mornings to wait for and without client sites:
/// what lets a client who didn't pay go on, and what is left to a person.
/// </summary>
[Collection(AgreementsCollection.Name)]
public sealed class ContractToCashWorkflowTests
{
    private readonly AgreementsTestHost _host;

    public ContractToCashWorkflowTests(AgreementsTestHost host)
    {
        _host = host;
    }

    [Theory]
    [InlineData("paid", AgreementStatus.Active, null)]
    [InlineData("paid by the client, signed in", AgreementStatus.Active, null)]
    [InlineData("paid, another agreement is overdue", AgreementStatus.Active, "The client's site stays closed")]
    [InlineData("written off", AgreementStatus.Paused, "The agreement and the client's site stay suspended.")]
    [InlineData("void", AgreementStatus.Paused, "The agreement and the client's site stay suspended.")]
    [InlineData("canceled", AgreementStatus.Canceled, null)]
    public async Task AnAgreementSuspendedForAnOverdueInvoice_GoesOnOnlyOnceItIsPaid(string how, AgreementStatus expected, string notice)
    {
        // Arrange: suspended by the workflow.
        var tenant = await CreateTenantAsync();
        await _host.Host.RunRecipeAsync(tenant.Name, ReadRecipe());
        var accountId = await CreateAccountAsync(tenant);
        var (id, invoice) = await CreateOverdueAsync(tenant, accountId);
        Assert.Equal(AgreementStatus.Paused, await ReadStatusAsync(tenant, id));
        Assert.Contains(await ReadNoticesAsync(tenant), text => text.Contains("was suspended", StringComparison.Ordinal));

        if (how == "paid, another agreement is overdue")
        {
            var (other, _) = await CreateOverdueAsync(tenant, accountId);
            Assert.Equal(AgreementStatus.Paused, await ReadStatusAsync(tenant, other));
        }

        // Act
        await _host.InTenantAsync(tenant, async services =>
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var commands = services.GetRequiredService<IInvoiceCommandService>();

            switch (how)
            {
                case "written off":
                    Assert.True((await commands.WriteOffAsync(invoice.ItemId, "They closed", cancellationToken)).Succeeded);
                    break;
                case "void":
                    Assert.True((await commands.VoidAsync(invoice.ItemId, "Wrong price", cancellationToken)).Succeeded);
                    break;
                case "canceled":
                    Assert.True((await services.GetRequiredService<IAgreementLifecycleService>().ApplyAsync(id, AgreementAction.Cancel, cancellationToken)).Succeeded);
                    break;
                default:
                    if (how == "paid by the client, signed in")
                    {
                        SignIn(services, "pat");
                    }

                    Assert.True((await services.GetRequiredService<ITransactionCommandService>().RecordPaymentAsync(invoice.TransactionId, new TransactionPaymentRequest { Amount = invoice.AmountDue }, cancellationToken)).Succeeded);
                    break;
            }
        });
        await SyncAsync(tenant, id);

        // Assert
        Assert.Equal(expected, await ReadStatusAsync(tenant, id));
        var notices = await ReadNoticesAsync(tenant);

        if (notice is null)
        {
            Assert.DoesNotContain(notices, text => text.Contains("stay suspended", StringComparison.Ordinal) || text.Contains("stays closed", StringComparison.Ordinal));
        }
        else
        {
            Assert.Contains(notices, text => text.Contains(notice, StringComparison.Ordinal));
        }

        Assert.DoesNotContain(notices, text => text.Contains("site is open again", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public async Task AClientWithoutAPaymentMethod_IsChasedOnlyWhileTheAgreementIsChargedAutomatically(bool isSwitchedToByHand, int tasks)
    {
        // Arrange
        var tenant = await CreateTenantAsync();
        var accountId = await CreateAccountAsync(tenant);
        var id = await CreateAgreementAsync(tenant, accountId, AgreementCollectionMode.AutoPay);
        await SyncAsync(tenant, id);

        if (isSwitchedToByHand)
        {
            await _host.InTenantAsync(tenant, async services =>
            {
                var manager = services.GetRequiredService<IAgreementManager>();
                var agreement = await manager.FindByIdAsync(id, TestContext.Current.CancellationToken);
                agreement.Put(new AgreementBillingTerms { CollectionMode = AgreementCollectionMode.Manual });
                await manager.UpdateAsync(agreement, cancellationToken: TestContext.Current.CancellationToken);
            });
        }

        await _host.Host.RunRecipeAsync(tenant.Name, ReadRecipe());

        // Act
        await _host.InTenantAsync(tenant, services => services.GetRequiredService<IWorkflowManager>().TriggerEventAsync(
            "AgreementPaymentSetupMissingEvent",
            new Dictionary<string, object> { ["AgreementId"] = id, ["AccountId"] = accountId, ["Number"] = "SA-1", ["Name"] = "Managed services" },
            id));

        // Assert: the account has no e-mail address, so the task says that the client wasn't asked.
        var opened = await ReadTicketsAsync(tenant);
        Assert.Equal(tasks, opened.Count);
        Assert.All(opened, ticket => Assert.Contains("still has no payment method", ticket.DisplayText, StringComparison.Ordinal));
        Assert.Contains(await ReadNoticesAsync(tenant), text => text.Contains("No payment method for agreement SA-1", StringComparison.Ordinal));
    }

    // Someone, or a run that ended without the money, suspended it before: the workflow leaves it so, and says that it was paid.
    [Fact]
    public async Task AnAgreementTheWorkflowDidNotSuspend_StaysSuspendedOnceItIsPaid_AndTheTeamIsTold()
    {
        // Arrange
        var tenant = await CreateTenantAsync();
        await _host.Host.RunRecipeAsync(tenant.Name, ReadRecipe());
        var (id, invoice) = await CreateOverdueAsync(tenant, await CreateAccountAsync(tenant), isSuspended: true);
        Assert.Contains(await ReadNoticesAsync(tenant), text => text.Contains("couldn't be suspended", StringComparison.Ordinal));

        // Act
        await _host.InTenantAsync(tenant, async services => Assert.True((await services.GetRequiredService<ITransactionCommandService>().RecordPaymentAsync(invoice.TransactionId, new TransactionPaymentRequest { Amount = invoice.AmountDue }, TestContext.Current.CancellationToken)).Succeeded));
        await SyncAsync(tenant, id);

        // Assert
        Assert.Equal(AgreementStatus.Paused, await ReadStatusAsync(tenant, id));
        Assert.Contains(await ReadNoticesAsync(tenant), text => text.Contains("is paid up, but still suspended", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AClientWhoCouldNotBeToldThatTheTermEnds_IsNamedInTheRenewalTask()
    {
        // Arrange (the account has no e-mail address)
        var tenant = await CreateTenantAsync();
        await _host.Host.RunRecipeAsync(tenant.Name, ReadRecipe());

        // Act
        await _host.InTenantAsync(tenant, async services => await services.GetRequiredService<IWorkflowManager>().TriggerEventAsync(
            "AgreementExpiringEvent",
            new Dictionary<string, object> { ["AgreementId"] = "a", ["AccountId"] = "b", ["Number"] = "SA-1", ["Name"] = "Managed services", ["EndDate"] = new DateOnly(2027, 1, 31) },
            "a"));

        // Assert
        var ticket = Assert.Single(await ReadTicketsAsync(tenant));
        Assert.Contains("Renew agreement SA-1", ticket.DisplayText, StringComparison.Ordinal);
        var message = await _host.InTenantAsync(tenant, async services => (await services.GetRequiredService<ISession>().Query<TimelineEntry>(collection: TimelineConstants.CollectionName).ListAsync(TestContext.Current.CancellationToken)).Single(entry => entry.Subject.Id == ticket.ContentItemId && !string.IsNullOrEmpty(entry.Body)).Body);
        Assert.Contains("They weren't told that the term ends: the account has no e-mail address", message, StringComparison.Ordinal);
    }

    // What Resume Child Tenant puts out: which sites it opened, those that couldn't change, or only an error when it failed
    // before it looked for a site.
    [Fact]
    public async Task WhatResumingASiteCameTo_DecidesWhetherTheTeamIsTold()
    {
        // Arrange
        var tenant = await CreateTenantAsync();
        await _host.Host.RunRecipeAsync(tenant.Name, ReadRecipe());
        List<object> none = [];
        List<object> site = [new Dictionary<string, object> { ["Name"] = "Fabrikam" }];
        var outputs = new Dictionary<string, Dictionary<string, object>>
        {
            ["opened"] = new() { ["Changed"] = true, ["ChildTenants"] = site, ["Skipped"] = none },
            ["running already"] = new() { ["Changed"] = false, ["ChildTenants"] = site, ["Skipped"] = none },
            ["busy"] = new() { ["Error"] = "Busy", ["IsBusy"] = true, ["Changed"] = false, ["ChildTenants"] = site, ["Skipped"] = none },
            ["suspended by a person"] = new() { ["Error"] = "Suspended", ["Changed"] = false, ["ChildTenants"] = none, ["Skipped"] = site },
            ["no site"] = new() { ["Error"] = "None", ["Changed"] = false, ["ChildTenants"] = none, ["Skipped"] = none },
            ["failed early"] = new() { ["Error"] = "No owner", ["IsBusy"] = false },
        };

        // Act
        var opened = await WhereTrueAsync("Was a site opened?");
        var told = await WhereTrueAsync("Is it about a site of the client?");

        // Assert
        Assert.Equal(["opened"], opened);
        Assert.Equal(["opened", "running already", "busy", "suspended by a person", "failed early"], told);

        Task<List<string>> WhereTrueAsync(string step)
            => _host.InTenantAsync(tenant, async services =>
            {
                var activity = ReadRecipe()["steps"].AsArray().Single(item => item["name"].GetValue<string>() == "WorkflowType")["data"].AsArray()
                    .SelectMany(workflow => workflow["Activities"].AsArray())
                    .Single(item => item["Properties"]["ActivityMetadata"]?["Title"]?.GetValue<string>() == step);
                var condition = new WorkflowExpression<bool>(activity["Properties"]["Condition"]["Expression"].GetValue<string>());
                List<string> found = [];

                foreach (var (how, output) in outputs)
                {
                    var workflow = new WorkflowExecutionContext(new WorkflowType(), new Workflow { WorkflowId = "w" }, null, new Dictionary<string, object> { ["ChildTenant"] = output }, null, [], null, []);

                    if (await services.GetRequiredService<IWorkflowScriptEvaluator>().EvaluateAsync(condition, workflow))
                    {
                        found.Add(how);
                    }

                    Assert.Empty(workflow.ScriptErrors);
                }

                return found;
            });
    }

    // A site that makes no client sites still opens the onboarding task and tells the team.
    [Theory]
    [InlineData("agreement", "The onboarding task is in Tickets.", 1)]
    [InlineData("one-time work", "The onboarding task is in Tickets.", 1)]
    [InlineData("renewal", "It renews an agreement", 0)]
    public async Task ASignedProposal_IsHandledWithoutClientSites(string what, string notice, int tasks)
    {
        // Arrange
        var tenant = await CreateTenantAsync(ProposalsConstants.Features.Area);
        await _host.Host.RunRecipeAsync(tenant.Name, ReadRecipe());
        var accountId = await CreateAccountAsync(tenant);

        // Act
        await _host.InTenantAsync(tenant, async services => await services.GetRequiredService<IWorkflowManager>().TriggerEventAsync(
            "ProposalConvertedEvent",
            new Dictionary<string, object>
            {
                ["EstimateId"] = "e",
                ["Number"] = "EST-1",
                ["Client"] = "Account:" + accountId,
                ["SignerName"] = "Robin",
                ["AgreementId"] = what == "one-time work" ? null : "a",
                ["RenewsAgreementId"] = what == "renewal" ? "b" : null,
            },
            "e"));

        // Assert
        var tickets = await ReadTicketsAsync(tenant);
        Assert.Equal(tasks, tickets.Count);
        Assert.All(tickets, ticket => Assert.Equal("Onboard Fabrikam", ticket.DisplayText));
        Assert.Contains(notice, Assert.Single(await ReadNoticesAsync(tenant)), StringComparison.Ordinal);
    }

    // The recipe as it is shipped, but turned on, and going on at once where it waits until the next morning.
    private static JsonObject ReadRecipe()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "CrestApps.OrchardCore.slnx")))
        {
            directory = directory.Parent;
        }

        var recipe = JsonNode.Parse(File.ReadAllText(Path.Combine(directory.FullName, "src", "Modules", "CrestApps.OrchardCore.Proposals", "Recipes", "contract-to-cash-workflows.recipe.json"))).AsObject();

        foreach (var workflow in recipe["steps"].AsArray().Single(step => step["name"].GetValue<string>() == "WorkflowType")["data"].AsArray())
        {
            workflow["IsEnabled"] = true;
            var transitions = workflow["Transitions"].AsArray();

            foreach (var wait in workflow["Activities"].AsArray().Where(activity => activity["Name"].GetValue<string>() == "ExecuteWorkflowTask").Select(activity => activity["ActivityId"].GetValue<string>()))
            {
                var next = transitions.Single(transition => transition["SourceActivityId"].GetValue<string>() == wait)["DestinationActivityId"].GetValue<string>();

                foreach (var transition in transitions.Where(transition => transition["DestinationActivityId"].GetValue<string>() == wait))
                {
                    transition["DestinationActivityId"] = next;
                }
            }
        }

        return recipe;
    }

    private Task<TestTenant> CreateTenantAsync(params string[] features)
        => _host.CreateTenantAsync([UsersConstants.Feature.Account, AccountsConstants.MembersFeature, AgreementInvoicingConstants.Features.Area, "CrestApps.OrchardCore.Recipes", .. features]);

    private Task<List<ContentItem>> ReadTicketsAsync(TestTenant tenant)
        => _host.InTenantAsync(tenant, async services => (await services.GetRequiredService<ISession>().Query<ContentItem>().ListAsync(TestContext.Current.CancellationToken)).Where(item => item.ContentType == "Ticket").ToList());

    private Task<string> CreateAccountAsync(TestTenant tenant)
        => _host.InTenantAsync(tenant, async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var account = await contentManager.NewAsync(AccountsConstants.ContentTypes.Account);
            account.DisplayText = "Fabrikam";
            await contentManager.CreateAsync(account, VersionOptions.Published);

            return account.ContentItemId;
        });

    private Task<string> CreateAgreementAsync(TestTenant tenant, string accountId, AgreementCollectionMode mode)
        => _host.InTenantAsync(tenant, async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var agreement = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
            agreement.Name = "Managed services";
            agreement.AccountId = accountId;
            agreement.Currency = "USD";
            agreement.TimeZoneId = "UTC";
            agreement.Status = AgreementStatus.Active;
            agreement.StartDate = new DateOnly(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1);
            agreement.Additions = [new AgreementAddition { Id = "support", Description = "Support", Quantity = 1, UnitPrice = 300m, ProRata = AdditionProRata.Daily }];
            agreement.Put(new AgreementBillingTerms { CollectionMode = mode });
            SignIn(services, "admin", new Claim(ClaimTypes.Role, "Administrator"));
            await manager.CreateAsync(agreement, TestContext.Current.CancellationToken);

            return agreement.ItemId;
        });

    // An agreement whose invoice was due the day before yesterday, and what its workflows did about it.
    private async Task<(string AgreementId, Invoice Invoice)> CreateOverdueAsync(TestTenant tenant, string accountId, bool isSuspended = false)
    {
        var id = await CreateAgreementAsync(tenant, accountId, AgreementCollectionMode.Manual);
        var billed = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IAgreementBillingService>().StartAsync(id, cancellationToken: TestContext.Current.CancellationToken));
        Assert.True(billed.Succeeded, string.Join(" ", billed.Errors));
        await SyncAsync(tenant, id);
        var invoice = await _host.InTenantAsync(tenant, async services =>
        {
            var record = await services.GetRequiredService<IAgreementBillingService>().FindAsync(id, TestContext.Current.CancellationToken);
            var store = services.GetRequiredService<IInvoiceStore>();
            var due = await store.FindByIdAsync(Assert.Single(record.Invoices).InvoiceId, TestContext.Current.CancellationToken);
            due.DueDate = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-2);
            await store.UpdateAsync(due, TestContext.Current.CancellationToken);

            return due;
        });

        if (isSuspended)
        {
            await _host.InTenantAsync(tenant, async services => Assert.True((await services.GetRequiredService<IAgreementLifecycleService>().ApplyAsync(id, AgreementAction.Suspend, TestContext.Current.CancellationToken)).Succeeded));
        }

        await SyncAsync(tenant, id);

        return (id, invoice);
    }

    // As the hourly task does it, twice: what the first run starts is saved once its scope ends.
    private async Task SyncAsync(TestTenant tenant, string id)
    {
        for (var i = 0; i < 2; i++)
        {
            await _host.InTenantAsync(tenant, services => services.GetRequiredService<IAgreementBillingService>().SyncAsync(id, TestContext.Current.CancellationToken));
        }
    }

    private Task<AgreementStatus> ReadStatusAsync(TestTenant tenant, string id)
        => _host.InTenantAsync(tenant, async services => (await services.GetRequiredService<IAgreementManager>().FindByIdAsync(id, TestContext.Current.CancellationToken)).Status);

    private Task<List<string>> ReadNoticesAsync(TestTenant tenant)
        => _host.InTenantAsync(tenant, async services => (await services.GetRequiredService<ISession>().Query<Notification>(collection: NotificationConstants.NotificationCollection).ListAsync(TestContext.Current.CancellationToken)).Select(notification => $"{notification.Subject}: {notification.Summary}").ToList());

    private static void SignIn(IServiceProvider services, string userName, params Claim[] claims)
        => services.GetRequiredService<IHttpContextAccessor>().HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userName), new Claim(ClaimTypes.Name, userName), .. claims], "Test"));
}
