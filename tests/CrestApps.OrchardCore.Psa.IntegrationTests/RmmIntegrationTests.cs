using System.Net;
using System.Text;
using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.DataConnectors;
using CrestApps.OrchardCore.DataConnectors.Services;
using CrestApps.OrchardCore.DataConnectors.Http;
using CrestApps.OrchardCore.DataConnectors.Models;
using CrestApps.OrchardCore.Integrations.Rmm;
using CrestApps.OrchardCore.Integrations.Rmm.Models;
using CrestApps.OrchardCore.Integrations.Rmm.NinjaOne;
using CrestApps.OrchardCore.Tickets.Core.Indexes;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore;
using OrchardCore.ContentManagement;
using YesSql;

namespace CrestApps.OrchardCore.Psa.IntegrationTests;

/// <summary>
/// The RMM integration (WP15-T05) on a real tenant, through its webhook endpoint: the tool's condition webhook, sent
/// twice, opens one ticket on the triage desk; a wrong key is refused; the reset webhook solves the ticket. The payloads
/// are samples in the documented NinjaOne shape; nothing is sent to an RMM tool.
/// </summary>
[Collection(PsaCollection.Name)]
public sealed class RmmIntegrationTests
{
    private const string WebhookKey = "integration-webhook-key";

    // The alert times are set when the test runs: the provider webhook inbox refuses a delivery older than its
    // freshness window (gap G8).
    private const string Triggered = """
        {"id": 5101, "activityTime": {time}, "deviceId": 77, "severity": "MAJOR", "seriesUid": "series-int-1",
         "activityType": "CONDITION", "statusCode": "TRIGGERED", "sourceName": "Disk space",
         "subject": "Disk C: free space below 10%", "message": "Disk C: has 8 GB free."}
        """;

    private const string Reset = """
        {"id": 5102, "activityTime": {time}, "deviceId": 77, "severity": "MAJOR", "seriesUid": "series-int-1",
         "activityType": "CONDITION", "statusCode": "RESET", "sourceName": "Disk space",
         "subject": "Disk C: free space below 10%", "message": "Disk C: has 30 GB free."}
        """;

    private readonly PsaTestHost _host;

    public RmmIntegrationTests(PsaTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task Webhook_SameAlertTwice_OneTicket_ThenClearedSolvesIt()
    {
        // Arrange: a tenant with the RMM integration, a data connection holding the webhook key, a connection.
        var tenant = await _host.CreateTenantAsync(RmmConstants.Features.Rmm, RmmConstants.Features.NinjaOne);
        var connectionId = await AddConnectionAsync(tenant);

        // Act: the same delivery twice, a wrong key, then the clear.
        var triggered = At(Triggered, TimeSpan.FromMinutes(-10));
        var first = await PostAsync(tenant, connectionId, triggered, WebhookKey);
        var replay = await PostAsync(tenant, connectionId, triggered, WebhookKey);
        var forged = await PostAsync(tenant, connectionId, triggered.Replace("5101", "5199", StringComparison.Ordinal), "wrong-key");
        var alert = await WaitForAsync(tenant, alert => alert.TicketId is not null);

        // Assert: one ticket on the triage desk, without an account.
        Assert.Equal(HttpStatusCode.OK, first);
        Assert.Equal(HttpStatusCode.OK, replay);
        Assert.Equal(HttpStatusCode.Unauthorized, forged);
        Assert.Equal(1, await RmmTicketCountAsync(tenant));
        Assert.Null(alert.AccountId);

        var cleared = await PostAsync(tenant, connectionId, At(Reset, TimeSpan.FromMinutes(-1)), WebhookKey);
        alert = await WaitForAsync(tenant, alert => alert.Status == RmmAlertStatus.Cleared);

        Assert.Equal(HttpStatusCode.OK, cleared);
        Assert.True(alert.Resolved);
        Assert.Equal(1, await RmmTicketCountAsync(tenant));

        var category = await _host.InTenantAsync(tenant, async services =>
        {
            var ticket = await services.GetRequiredService<ITicketService>().GetAsync(alert.TicketId);

            return ticket.TryGet<TicketPart>(out var part) ? part.StatusCategory : (TicketStatusCategory?)null;
        });

        Assert.Equal(TicketStatusCategory.Solved, category);
    }

    [Fact]
    public async Task Webhook_SignedButOlderThanTheFreshnessWindow_IsRefused_AndOpensNoTicket()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync(RmmConstants.Features.Rmm, RmmConstants.Features.NinjaOne);
        var connectionId = await AddConnectionAsync(tenant);

        // Act: a correctly signed delivery whose alert happened a month ago, as a captured webhook replayed after the
        // inbox forgot it.
        var replayed = await PostAsync(tenant, connectionId, At(Triggered, TimeSpan.FromDays(-30)), WebhookKey);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, replayed);
        Assert.Equal(0, await RmmTicketCountAsync(tenant));
    }

    [Fact]
    public async Task AdminPages_Render()
    {
        // Arrange: a bare tenant (no session policy, so a cookie signs in) with the integration and a connection.
        var tenant = await _host.CreateTenantFromRecipeAsync(PsaTestHost.BlankRecipeName, RmmConstants.Features.Rmm, RmmConstants.Features.NinjaOne);
        var connectionId = await AddConnectionAsync(tenant);

        // Act
        var pages = new Dictionary<string, HttpStatusCode>();

        foreach (var path in new[]
        {
            "Admin/integrations/rmm/connections",
            "Admin/integrations/rmm/connections/create",
            $"Admin/integrations/rmm/connections/edit/{connectionId}",
            "Admin/integrations/rmm/mappings",
            "Admin/integrations/rmm/mappings/create",
            "Admin/integrations/rmm/alerts",
        })
        {
            pages[path] = await PsaAdminPages.GetAsync(_host, tenant, path);
        }

        // Assert
        Assert.Empty(pages.Where(page => page.Value != HttpStatusCode.OK).Select(page => $"{page.Key}: {page.Value}"));
    }

    // A payload with its alert time set this far from now, in NinjaOne's seconds since the epoch.
    private static string At(string payload, TimeSpan fromNow)
        => payload.Replace("{time}", DateTimeOffset.UtcNow.Add(fromNow).ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture) + ".0", StringComparison.Ordinal);

    // A data connection holding the webhook key, and a connection that sends unmapped alerts to the first desk.
    private Task<string> AddConnectionAsync(PsaTenant tenant)
        => _host.InTenantAsync(tenant, async services =>
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var desk = (await services.GetRequiredService<ICatalog<TicketDesk>>().GetAllAsync(cancellationToken)).FirstOrDefault();

            if (desk is null)
            {
                var desks = services.GetRequiredService<ICatalogManager<TicketDesk>>();
                desk = await desks.NewAsync(cancellationToken: cancellationToken);
                desk.Name = "Triage";
                await desks.CreateAsync(desk, cancellationToken);
            }

            var dataConnection = new DataConnection { ItemId = IdGenerator.GenerateId() };
            dataConnection.Name = "rmm-tool";
            dataConnection.DisplayText = "RMM tool";
            dataConnection.Connector = DataConnectorConstants.Connectors.HttpApi;
            dataConnection.Put(new HttpConnectionSettings { BaseUrl = "https://rmm.example.com" });
            services.GetRequiredService<IDataConnectionSecretManager>().Set(dataConnection, RmmConstants.WebhookSecretName, WebhookKey);
            await services.GetRequiredService<IDataConnectionStore>().CreateAsync(dataConnection, cancellationToken);

            var connections = services.GetRequiredService<ICatalogManager<RmmConnection>>();
            var connection = await connections.NewAsync(cancellationToken: cancellationToken);
            connection.Name = "Monitoring";
            connection.Provider = NinjaOneRmmProvider.ProviderName;
            connection.DataConnectionId = dataConnection.ItemId;
            connection.TriageDeskId = desk.ItemId;
            connection.AutoResolve = true;

            var validation = await connections.ValidateAsync(connection, cancellationToken);
            Assert.True(validation.Succeeded, string.Join("; ", validation.Errors.Select(error => error.ErrorMessage)));
            await connections.CreateAsync(connection, cancellationToken);

            return connection.ItemId;
        });

    private async Task<HttpStatusCode> PostAsync(PsaTenant tenant, string connectionId, string body, string key)
    {
        var settings = _host.GetSettings(tenant.Name);
        using var client = new HttpClient { BaseAddress = _host.BaseAddress };
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{settings.RequestUrlPrefix}/rmm/webhooks/{connectionId}")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };

        request.Headers.Add(NinjaOneRmmProvider.KeyHeader, key);

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        return response.StatusCode;
    }

    // The webhook is acted on after the answer is sent, so the test waits for the alert record.
    private async Task<RmmAlert> WaitForAsync(PsaTenant tenant, Func<RmmAlert, bool> condition)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            var alert = await _host.InTenantAsync(tenant, async services =>
                (await services.GetRequiredService<ICatalog<RmmAlert>>().GetAllAsync(TestContext.Current.CancellationToken)).SingleOrDefault());

            if (alert is not null && condition(alert))
            {
                return alert;
            }

            await Task.Delay(100, TestContext.Current.CancellationToken);
        }

        throw new TimeoutException("The RMM alert was not handled in time.");
    }

    private Task<int> RmmTicketCountAsync(PsaTenant tenant)
        => _host.InTenantAsync(tenant, services => services.GetRequiredService<ISession>()
            .QueryIndex<TicketIndex>(index => index.Channel == RmmConstants.TicketChannel)
            .CountAsync(TestContext.Current.CancellationToken));
}
