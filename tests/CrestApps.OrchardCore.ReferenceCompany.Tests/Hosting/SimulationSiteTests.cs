using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Transports;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Transactions.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.ReferenceCompany.Tests.Hosting;

/// <summary>
/// What a site of the test host does with a clock and an outbound recorder.
/// </summary>
public sealed class SimulationSiteTests : IClassFixture<SimulationSiteFixture>
{
    private readonly SimulationSiteFixture _site;

    public SimulationSiteTests(SimulationSiteFixture site)
    {
        _site = site;
        _site.Outbound.Clear();
    }

    [Fact]
    public async Task IssuedInvoice_DueIn30Days_CountsFromTheSimulatedDayOfTheSite()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var invoice = await _site.InTenantAsync(async services =>
        {
            var terms = services.GetRequiredService<ICatalogManager<PaymentTerm>>();
            var term = await terms.NewAsync(cancellationToken: cancellationToken);
            term.Name = "Net 30";
            term.Kind = PaymentTermKind.NetDays;
            term.Days = 30;
            await terms.CreateAsync(term, cancellationToken);

            var manager = services.GetRequiredService<IInvoiceManager>();
            var draft = await manager.NewAsync(cancellationToken: cancellationToken);
            draft.Currency = "USD";
            draft.PaymentTermId = term.ItemId;
            draft.BillTo = new DocumentParty { Contact = new() { Name = "Pat Payer", Email = "pat@example.com" } };
            draft.Lines.Add(new DocumentLine { Id = "line-1", Name = "Consulting", Quantity = 1m, UnitPrice = 100m });
            await manager.CreateAsync(draft, cancellationToken);

            var issued = await services.GetRequiredService<IInvoiceCommandService>().IssueAsync(draft.ItemId, cancellationToken);
            Assert.True(issued.Succeeded, string.Join(" ", issued.Errors));

            return issued.Invoice;
        });

        Assert.Equal(new DateOnly(2026, 12, 7), invoice.IssueDate);
        Assert.Equal(new DateOnly(2027, 1, 6), invoice.DueDate);
    }

    [Fact]
    public async Task IgnoredWork_LeavesWhatWasCaughtBeforeIt()
    {
        await SendAsync("before");
        await _site.Outbound.IgnoreAsync(() => SendAsync("meanwhile"));
        await SendAsync("after");

        Assert.Equal(["/before", "/after"], _site.Outbound.Requests.Select(request => request.Url.AbsolutePath));

        Task SendAsync(string path)
            => _site.InTenantAsync(async services =>
            {
                using var http = services.GetRequiredService<IHttpClientFactory>().CreateClient();
                using var response = await http.GetAsync($"https://partner.example.com/{path}", TestContext.Current.CancellationToken);

                return response.StatusCode;
            });
    }

    [Fact]
    public async Task OpenIdToken_IssuedAndUsed_IsStillValid()
    {
        using var http = new HttpClient { BaseAddress = _site.Host.BaseAddress };
        using var response = await http.PostAsync("connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "password",
            ["client_id"] = "assistant",
            ["client_secret"] = "assistant-secret-0123456789",
            ["scope"] = "site roles",
            ["username"] = TestSiteLogin.UserName,
            ["password"] = TestSiteLogin.Password,
        }), TestContext.Current.CancellationToken);

        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, body);
        var token = JsonNode.Parse(body)["access_token"].GetValue<string>();

        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        Assert.Equal(TestSiteLogin.UserName, await http.GetStringAsync(SimulationSiteFixture.WhoAmIPath, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Workflow_ThatSendsAnEmailATextANotificationAndAWebhook_IsRecordedAndNothingLeaves()
    {
        var status = await _site.InTenantAsync(async services =>
        {
            var workflowType = CreateWorkflow(
                ("EmailTask", new JsonObject
                {
                    ["Recipients"] = Expression("dana.reed@example.com"),
                    ["Subject"] = Expression("Your order"),
                    ["TextBody"] = Expression("It is on its way."),
                }),
                ("SmsTask", new JsonObject
                {
                    ["PhoneNumber"] = Expression("+15125550101"),
                    ["Body"] = Expression("Your order left today."),
                }),
                ("NotifyUserTask", new JsonObject
                {
                    ["UserNames"] = Expression(TestSiteLogin.UserName.ToUpperInvariant()),
                    ["Subject"] = Expression("Order shipped"),
                    ["Summary"] = Expression("Order shipped"),
                    ["TextBody"] = Expression("The order of Dana Reed left."),
                }),
                ("HttpRequestTask", new JsonObject
                {
                    ["Url"] = Expression("https://hooks.example.com/orders"),
                    ["HttpMethod"] = "POST",
                    ["Headers"] = Expression(string.Empty),
                    ["Body"] = Expression("{\"order\":1042}"),
                    ["ContentType"] = Expression("application/json"),
                    ["HttpResponseCodes"] = "200",
                }));

            await services.GetRequiredService<IWorkflowTypeStore>().SaveAsync(workflowType);
            var context = await services.GetRequiredService<IWorkflowManager>().StartWorkflowAsync(workflowType);

            return (context.Status, context.Workflow.FaultMessage);
        });

        Assert.True(status.Status == WorkflowStatus.Finished, status.FaultMessage);

        var email = Assert.Single(_site.Outbound.Emails, email => email.To == "dana.reed@example.com");
        Assert.Equal("Your order", email.Subject);
        Assert.Equal("It is on its way.", email.Body);

        var text = Assert.Single(_site.Outbound.Texts);
        Assert.Equal("+15125550101", text.To);
        Assert.Equal("Your order left today.", text.Body);

        var notification = Assert.Single(_site.Outbound.Notifications);
        Assert.Equal(TestSiteLogin.UserName, notification.UserName);
        Assert.Equal("Order shipped", notification.Subject);
        Assert.Equal("The order of Dana Reed left.", notification.Body);

        var request = Assert.Single(_site.Outbound.Requests);
        Assert.Equal("https://hooks.example.com/orders", request.Url.AbsoluteUri);
        Assert.Equal("POST", request.Method);
        Assert.Equal("{\"order\":1042}", request.Body);
    }

    [Fact]
    public async Task EmailTransports_HaveNoneThatOpensAMailServerItself()
    {
        var transports = await _site.InTenantAsync(services => Task.FromResult(services.GetServices<IEmailTransport>().Select(transport => transport.GetType()).ToList()));

        // The names are the code's, so a rename or another transport that connects by itself fails here.
        Assert.Equal([typeof(OrchardCoreEmailTransport)], transports);
    }

    [Fact]
    public async Task HttpClient_ToAnAllowedHost_ReachesIt()
    {
        _site.Outbound.AllowedHosts.Add(_site.Host.BaseAddress.Authority);

        try
        {
            var status = await _site.InTenantAsync(async services =>
            {
                var http = services.GetRequiredService<IHttpClientFactory>().CreateClient("anything");
                using var response = await http.GetAsync(new Uri(_site.Host.BaseAddress, "no-such-page"), TestContext.Current.CancellationToken);

                return response.StatusCode;
            });

            Assert.Equal(HttpStatusCode.NotFound, status);
            Assert.Empty(_site.Outbound.Requests);
        }
        finally
        {
            _site.Outbound.AllowedHosts.Clear();
        }
    }

    [Fact]
    public async Task HttpClient_SentWithoutWaiting_IsRecordedToo()
    {
        await _site.InTenantAsync(services =>
        {
            var http = services.GetRequiredService<IHttpClientFactory>().CreateClient("anything");
            using var request = new HttpRequestMessage(HttpMethod.Post, "https://hooks.example.com/now") { Content = new StringContent("hello") };
            using var response = http.Send(request, TestContext.Current.CancellationToken);

            return Task.FromResult(response.StatusCode);
        });

        var recorded = Assert.Single(_site.Outbound.Requests);
        Assert.Equal("https://hooks.example.com/now", recorded.Url.AbsoluteUri);
        Assert.Equal("hello", recorded.Body);
    }

    [Fact]
    public async Task HttpClient_RedirectedByAnAllowedHost_StaysThere()
    {
        _site.Outbound.AllowedHosts.Add(_site.Host.BaseAddress.Authority);

        try
        {
            var status = await _site.InTenantAsync(async services =>
            {
                var http = services.GetRequiredService<IHttpClientFactory>().CreateClient("anything");

                // A page that asks for a sign-in answers with a redirect.
                using var response = await http.GetAsync(new Uri(_site.Host.BaseAddress, "Admin"), TestContext.Current.CancellationToken);

                return response.StatusCode;
            });

            Assert.Equal(HttpStatusCode.Redirect, status);
        }
        finally
        {
            _site.Outbound.AllowedHosts.Clear();
        }
    }

    private static JsonObject Expression(string value)
        => new() { ["Expression"] = value };

    private static WorkflowType CreateWorkflow(params (string Name, JsonObject Properties)[] activities)
    {
        var workflowType = new WorkflowType
        {
            WorkflowTypeId = IdGenerator.GenerateId(),
            Name = "Order shipped",
            IsEnabled = true,
        };

        foreach (var (name, properties) in activities)
        {
            workflowType.Activities.Add(new ActivityRecord
            {
                ActivityId = IdGenerator.GenerateId(),
                Name = name,
                IsStart = workflowType.Activities.Count == 0,
                Properties = properties,
            });
        }

        for (var i = 1; i < workflowType.Activities.Count; i++)
        {
            workflowType.Transitions.Add(new Transition
            {
                Id = i,
                SourceActivityId = workflowType.Activities[i - 1].ActivityId,
                SourceOutcomeName = "Done",
                DestinationActivityId = workflowType.Activities[i].ActivityId,
            });
        }

        return workflowType;
    }
}
