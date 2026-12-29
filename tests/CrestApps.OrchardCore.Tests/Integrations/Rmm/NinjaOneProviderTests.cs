using System.Net;
using System.Text;
using CrestApps.Core;
using CrestApps.OrchardCore.DataConnectors;
using CrestApps.OrchardCore.DataConnectors.Http;
using CrestApps.OrchardCore.DataConnectors.Models;
using CrestApps.OrchardCore.Integrations.Rmm.NinjaOne;
using CrestApps.OrchardCore.Integrations.Rmm.Services;
using CrestApps.OrchardCore.Tests.DataConnectors;

namespace CrestApps.OrchardCore.Tests.Integrations.Rmm;

/// <summary>
/// WP15-T05: the NinjaOne provider against sample payloads written to the shape of NinjaOne's public API (v2) and its
/// webhook activities. No call leaves the test: a handler answers the requests and records them.
/// </summary>
public sealed class NinjaOneProviderTests
{
    [Fact]
    public void ConditionTriggered_RaisesAnAlertKeyedByItsSeries()
    {
        var alert = Provider(new RecordingHandler()).ReadWebhook(NinjaOneSamplePayloads.ConditionTriggered);

        Assert.NotNull(alert);
        Assert.False(alert.Cleared);
        Assert.Equal("4b0f2a8e-5c1d-4a9e-9f8b-2d7c6e1a3b40", alert.AlertKey);
        Assert.Equal("1287", alert.ExternalDeviceId);
        Assert.Equal("MAJOR", alert.Severity);
        Assert.Equal("Disk C: free space below 10%", alert.Title);
        Assert.Equal(new DateTime(2026, 12, 14, 14, 30, 0, DateTimeKind.Utc), alert.OccurredUtc);
    }

    [Fact]
    public void ConditionReset_ClearsTheSameAlert()
    {
        var provider = Provider(new RecordingHandler());
        var raised = provider.ReadWebhook(NinjaOneSamplePayloads.ConditionTriggered);
        var cleared = provider.ReadWebhook(NinjaOneSamplePayloads.ConditionReset);

        Assert.True(cleared.Cleared);
        Assert.Equal(raised.AlertKey, cleared.AlertKey);
    }

    [Fact]
    public void OtherActivities_AreNotAlerts()
    {
        var provider = Provider(new RecordingHandler());

        Assert.Null(provider.ReadWebhook(NinjaOneSamplePayloads.PatchActivity));
        Assert.Null(provider.ReadWebhook("not json"));
        Assert.Null(provider.ReadWebhook(string.Empty));
    }

    [Fact]
    public void DeliveryId_IsTheActivityId()
    {
        var provider = Provider(new RecordingHandler());

        Assert.Equal("activity-982341", provider.DeliveryId(NinjaOneSamplePayloads.ConditionTriggered));
        Assert.NotEqual(provider.DeliveryId(NinjaOneSamplePayloads.ConditionTriggered), provider.DeliveryId(NinjaOneSamplePayloads.ConditionReset));
    }

    [Fact]
    public void SignatureScheme_IsASharedKeyInItsCustomHeader()
    {
        var provider = Provider(new RecordingHandler());

        Assert.Equal("shared-key", provider.SignatureScheme);
        Assert.Equal(NinjaOneRmmProvider.KeyHeader, provider.SignatureHeader);
    }

    [Fact]
    public async Task ListDevices_GetsATokenOnce_AndReadsTheDevices()
    {
        var handler = new RecordingHandler();
        handler.Answers["/ws/oauth/token"] = NinjaOneSamplePayloads.Token;
        handler.Answers["/v2/devices-detailed"] = NinjaOneSamplePayloads.Devices;
        handler.Answers["/v2/organizations"] = NinjaOneSamplePayloads.Organizations;
        var provider = Provider(handler);

        var devices = await provider.ListDevicesAsync(Connection(), TestContext.Current.CancellationToken);
        var organizations = await provider.ListOrganizationsAsync(Connection(), TestContext.Current.CancellationToken);

        Assert.Equal(2, devices.Count);
        var workstation = devices[0];
        Assert.Equal("1287", workstation.ExternalId);
        Assert.Equal("12", workstation.ExternalOrganizationId);
        Assert.Equal("FRONTDESK-01", workstation.Name);
        Assert.Equal("WINDOWS_WORKSTATION", workstation.DeviceClass);
        Assert.Equal("5CG1234XYZ", workstation.SerialNumber);
        Assert.Equal("Contoso", workstation.Manufacturer);
        Assert.Equal("ProDesk 400", workstation.Model);
        Assert.Equal("Windows 11 Pro", workstation.OperatingSystem);
        Assert.Equal(new DateTime(2026, 12, 14, 14, 0, 0, DateTimeKind.Utc), workstation.LastContactUtc);

        // A server with no display name is named by its system name, and its BIOS serial stands in.
        Assert.Equal("SRV-FILES", devices[1].Name);
        Assert.Equal("BIOS-77", devices[1].SerialNumber);

        Assert.Equal([new RmmOrganizationInfo("12", "Acme Dental"), new RmmOrganizationInfo("15", "Initech")], organizations);

        // One token for both calls, client credentials in the form, bearer on the API calls.
        Assert.Single(handler.Requests, request => request.Path == "/ws/oauth/token");
        var token = handler.Requests.Single(request => request.Path == "/ws/oauth/token");
        Assert.Contains("grant_type=client_credentials", token.Body, StringComparison.Ordinal);
        Assert.Contains("client_id=client-1", token.Body, StringComparison.Ordinal);
        Assert.Contains("scope=monitoring", token.Body, StringComparison.Ordinal);
        Assert.All(handler.Requests.Where(request => request.Path != "/ws/oauth/token"), request => Assert.Equal("Bearer token-abc", request.Authorization));
        Assert.Contains(handler.Requests, request => request.Path == "/v2/devices-detailed" && request.Query.Contains("pageSize=500", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ListDevices_ReadsEveryPage()
    {
        var handler = new RecordingHandler();
        handler.Answers["/ws/oauth/token"] = NinjaOneSamplePayloads.Token;
        handler.PageAnswer = query => query.Contains("after=", StringComparison.Ordinal)
            ? "[{\"id\": 9001, \"organizationId\": 12, \"systemName\": \"LAST\"}]"
            : "[" + string.Join(",", Enumerable.Range(1, NinjaOneRmmProvider.PageSize).Select(id => $"{{\"id\": {id}, \"organizationId\": 12, \"systemName\": \"PC-{id}\"}}")) + "]";
        var provider = Provider(handler);

        var devices = await provider.ListDevicesAsync(Connection(), TestContext.Current.CancellationToken);

        Assert.Equal(NinjaOneRmmProvider.PageSize + 1, devices.Count);
        Assert.Contains(handler.Requests, request => request.Query.Contains($"after={NinjaOneRmmProvider.PageSize}", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ListDevices_WithoutAnHttpsAddress_Fails()
    {
        var provider = Provider(new RecordingHandler());

        await Assert.ThrowsAsync<InvalidOperationException>(() => provider.ListDevicesAsync(Connection("http://rmm.example.com"), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ListDevices_RefusedClient_Fails()
    {
        var handler = new RecordingHandler();
        handler.Statuses["/ws/oauth/token"] = HttpStatusCode.Unauthorized;
        var provider = Provider(handler);

        var exception = await Assert.ThrowsAsync<DataConnectorException>(() => provider.ListDevicesAsync(Connection(), TestContext.Current.CancellationToken));

        Assert.DoesNotContain("secret-1", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ListOrganizations_Throttled_TriesAgain()
    {
        var handler = new RecordingHandler();
        handler.Answers["/ws/oauth/token"] = NinjaOneSamplePayloads.Token;
        handler.Answers["/v2/organizations"] = NinjaOneSamplePayloads.Organizations;
        handler.FirstStatuses["/v2/organizations"] = new([HttpStatusCode.TooManyRequests, HttpStatusCode.TooManyRequests]);

        var organizations = await Provider(handler).ListOrganizationsAsync(Connection(), TestContext.Current.CancellationToken);

        Assert.Equal(2, organizations.Count);
        Assert.Equal(3, handler.Requests.Count(request => request.Path == "/v2/organizations"));
    }

    [Fact]
    public async Task ListOrganizations_ARevokedToken_IsAskedForAgain()
    {
        var handler = new RecordingHandler();
        handler.Answers["/ws/oauth/token"] = NinjaOneSamplePayloads.Token;
        handler.Answers["/v2/organizations"] = NinjaOneSamplePayloads.Organizations;
        handler.FirstStatuses["/v2/organizations"] = new([HttpStatusCode.Unauthorized]);

        var organizations = await Provider(handler).ListOrganizationsAsync(Connection(), TestContext.Current.CancellationToken);

        Assert.Equal(2, organizations.Count);
        Assert.Equal(2, handler.Requests.Count(request => request.Path == "/ws/oauth/token"));
    }

    [Fact]
    public async Task ListOrganizations_UsesTheConnectionsTokenAddressAndScope()
    {
        var handler = new RecordingHandler();
        handler.Answers["/custom/token"] = NinjaOneSamplePayloads.Token;
        handler.Answers["/v2/organizations"] = NinjaOneSamplePayloads.Organizations;
        var connection = Connection();
        connection.Connection.Put(new HttpConnectionSettings
        {
            BaseUrl = "https://app.ninjarmm.example",
            Authentication = new HttpAuthenticationSettings { ClientId = "client-1", TokenUrl = "https://app.ninjarmm.example/custom/token", Scope = "monitoring management" },
        });

        await Provider(handler).ListOrganizationsAsync(connection, TestContext.Current.CancellationToken);

        Assert.Contains("scope=monitoring+management", handler.Requests.Single(request => request.Path == "/custom/token").Body, StringComparison.Ordinal);
    }

    private static NinjaOneRmmProvider Provider(RecordingHandler handler)
        => new(new DataConnectionHttpSender(DataConnectorHttpTests.CreateClient(handler)));

    private static DataConnectorContext Connection(string baseUrl = "https://app.ninjarmm.example")
    {
        var connection = new DataConnection { ItemId = "dc-1", Name = "ninja", Connector = DataConnectorConstants.Connectors.HttpApi };
        connection.Put(new HttpConnectionSettings
        {
            BaseUrl = baseUrl,
            Authentication = new HttpAuthenticationSettings { Type = HttpAuthenticationType.OAuth2, ClientId = "client-1" },
        });

        return new DataConnectorContext(connection, new DictionarySecrets(new Dictionary<string, string> { [HttpAuthenticationSecrets.ClientSecret] = "secret-1" }));
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public Dictionary<string, string> Answers { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, HttpStatusCode> Statuses { get; } = new(StringComparer.Ordinal);

        /// <summary>The statuses a path answers with first, one a call, before its answer.</summary>
        public Dictionary<string, Queue<HttpStatusCode>> FirstStatuses { get; } = new(StringComparer.Ordinal);

        public Func<string, string> PageAnswer { get; set; }

        public List<(string Path, string Query, string Body, string Authorization)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri.AbsolutePath;
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add((path, request.RequestUri.Query, body, request.Headers.Authorization?.ToString()));

            if (FirstStatuses.TryGetValue(path, out var first) && first.TryDequeue(out var firstStatus))
            {
                return new HttpResponseMessage(firstStatus);
            }

            if (Statuses.TryGetValue(path, out var status))
            {
                return new HttpResponseMessage(status);
            }

            var answer = path == "/v2/devices-detailed" && PageAnswer is not null ? PageAnswer(request.RequestUri.Query) : Answers.GetValueOrDefault(path);

            return answer is null
                ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(answer, Encoding.UTF8, "application/json") };
        }
    }
}

/// <summary>
/// Sample NinjaOne payloads, written by hand to the shape NinjaOne documents for its public API (v2) and webhook
/// activities. They were not captured from a live account; names and ids are made up.
/// </summary>
internal static class NinjaOneSamplePayloads
{
    public const string Token = """
        {"access_token": "token-abc", "expires_in": 3600, "scope": "monitoring", "token_type": "Bearer"}
        """;

    public const string Organizations = """
        [
          {"id": 12, "name": "Acme Dental", "description": "", "nodeApprovalMode": "AUTOMATIC"},
          {"id": 15, "name": "Initech", "nodeApprovalMode": "MANUAL"}
        ]
        """;

    public const string Devices = """
        [
          {
            "id": 1287, "parentDeviceId": null, "organizationId": 12, "locationId": 3, "nodeClass": "WINDOWS_WORKSTATION",
            "nodeRoleId": 1, "rolePolicyId": 2, "approvalStatus": "APPROVED", "offline": false,
            "displayName": "FRONTDESK-01", "systemName": "FRONTDESK-01", "dnsName": "frontdesk-01.acme.local",
            "created": 1735689600.0, "lastContact": 1797256800.0, "lastUpdate": 1797256860.5,
            "system": {"manufacturer": "Contoso", "model": "ProDesk 400", "serialNumber": "5CG1234XYZ", "biosSerialNumber": "5CG1234XYZ"},
            "os": {"manufacturer": "Microsoft Corporation", "name": "Windows 11 Pro", "architecture": "64-bit"}
          },
          {
            "id": 1301, "organizationId": 15, "nodeClass": "WINDOWS_SERVER", "offline": true,
            "systemName": "SRV-FILES", "lastContact": 1797170400,
            "system": {"manufacturer": "Contoso", "model": "Rack 20", "biosSerialNumber": "BIOS-77"},
            "os": {"name": "Windows Server 2022 Standard"}
          }
        ]
        """;

    public const string ConditionTriggered = """
        {
          "id": 982341, "activityTime": 1797258600.0, "deviceId": 1287, "severity": "MAJOR", "priority": "HIGH",
          "seriesUid": "4b0f2a8e-5c1d-4a9e-9f8b-2d7c6e1a3b40", "activityType": "CONDITION", "statusCode": "TRIGGERED",
          "status": "TRIGGERED", "sourceConfigUid": "f2b7a1c0-0000-4000-8000-000000000001", "sourceName": "Disk space",
          "subject": "Disk C: free space below 10%", "message": "Disk C: has 8.2 GB free (7%).", "type": "Condition"
        }
        """;

    public const string ConditionReset = """
        {
          "id": 982377, "activityTime": 1797262200.0, "deviceId": 1287, "severity": "MAJOR", "priority": "HIGH",
          "seriesUid": "4b0f2a8e-5c1d-4a9e-9f8b-2d7c6e1a3b40", "activityType": "CONDITION", "statusCode": "RESET",
          "status": "RESET", "sourceConfigUid": "f2b7a1c0-0000-4000-8000-000000000001", "sourceName": "Disk space",
          "subject": "Disk C: free space below 10%", "message": "Disk C: has 31.0 GB free (26%).", "type": "Condition"
        }
        """;

    public const string PatchActivity = """
        {"id": 982400, "activityTime": 1797262300.0, "deviceId": 1287, "activityType": "PATCH_MANAGEMENT", "statusCode": "PATCH_MANAGEMENT_APPLY_PATCH_COMPLETED", "subject": "Patches applied"}
        """;
}
