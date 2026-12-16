using System.ComponentModel.DataAnnotations;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.BusinessHours;
using CrestApps.OrchardCore.BusinessHours.Services;
using CrestApps.OrchardCore.ContactCenter.AI;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Services;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Tests.Agent;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Modules.ContactCenter.AITools;

/// <summary>
/// The contact center setup pieces of issue #1412's part C9 and the usage checks: who dials out from a number is set
/// through the address manager, whose rule keeps an agent on one line; an address an entry point, a queue or an outbound
/// line uses is reported in use; and a business hours schedule a queue, entry point or dialer profile follows is kept,
/// now asked of every module through the business hours usage providers.
/// </summary>
public sealed class ContactCenterSetupAreaToolTests
{
    private readonly ContactCenterSetupToolHarness _harness = new();
    private readonly Mock<IOmnichannelChannelEndpointManager> _addresses = new();
    private readonly OmnichannelChannelEndpoint _line = new() { ItemId = "line-1", DisplayText = "Main line", Value = "+15550109000", Capabilities = ["Phone"] };
    private ValidationResultDetails _validation = new();

    public ContactCenterSetupAreaToolTests()
    {
        _line.AddressType = OmnichannelAddressTypes.PhoneNumber;
        _addresses.Setup(manager => manager.FindByIdAsync("line-1", It.IsAny<CancellationToken>())).Returns(() => ValueTask.FromResult(_line));
        _addresses.Setup(manager => manager.ValidateAsync(It.IsAny<OmnichannelChannelEndpoint>(), It.IsAny<CancellationToken>())).Returns(() => ValueTask.FromResult(_validation));

        _harness.Configure = services =>
        {
            services.AddSingleton(_addresses.Object);
            services.AddBusinessHoursScheduleUsage<ContactCenterScheduleUsage>();
        };
    }

    [Fact]
    public async Task SetOutboundLineAgents_SetsTheAgentsWhoDialOutFromANumber()
    {
        var json = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new SetOutboundLineAgentsTool(), _harness.Build(), new()
        {
            ["addressId"] = "line-1",
            ["users"] = new[] { "maria", "omar" },
        }));

        Assert.Equal(new[] { "maria", "omar" }, json.GetProperty("saved").GetProperty("agents").EnumerateArray().Select(agent => agent.GetString()));
        Assert.Equal(["user-maria", "user-omar"], CrestApps.OrchardCore.ContactCenter.Core.Services.ChannelEndpointOutboundLineResolver.GetUserIds(_line));
        _addresses.Verify(manager => manager.UpdateAsync(_line, It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SetOutboundLineAgents_RefusesWhatTheLineRuleRefuses()
    {
        _validation = new ValidationResultDetails();
        _validation.Fail(new ValidationResult("maria already dials out from Sales line. Remove them from that number's line first."));

        var result = await AgentToolTestContext.InvokeAsync(new SetOutboundLineAgentsTool(), _harness.Build(), new()
        {
            ["addressId"] = "line-1",
            ["users"] = new[] { "maria" },
        });

        Assert.Equal("Nothing was saved: maria already dials out from Sales line. Remove them from that number's line first.", result);
        Assert.False(_line.TryGet<OutboundLineSettings>(out _));
        _addresses.Verify(manager => manager.UpdateAsync(It.IsAny<OmnichannelChannelEndpoint>(), It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SetOutboundLineAgents_KeepsTheLinesAgents_WhenTheLineRuleRefuses()
    {
        _line.Put(new OutboundLineSettings { UserIds = ["user-omar"] });
        _validation = new ValidationResultDetails();
        _validation.Fail(new ValidationResult("maria already dials out from Sales line. Remove them from that number's line first."));

        await AgentToolTestContext.InvokeAsync(new SetOutboundLineAgentsTool(), _harness.Build(), new() { ["addressId"] = "line-1", ["users"] = new[] { "maria" } });

        Assert.Equal(["user-omar"], CrestApps.OrchardCore.ContactCenter.Core.Services.ChannelEndpointOutboundLineResolver.GetUserIds(_line));
    }

    [Fact]
    public async Task SetOutboundLineAgents_RefusesAnUnknownUserAndACallerWithoutThePermission()
    {
        var unknown = await AgentToolTestContext.InvokeAsync(new SetOutboundLineAgentsTool(), _harness.Build(), new() { ["addressId"] = "line-1", ["users"] = new[] { "nobody" } });
        var notAllowed = await AgentToolTestContext.InvokeAsync(new SetOutboundLineAgentsTool(), _harness.Build(authorize: (permission, _) => permission.Name != OmnichannelConstants.Permissions.ManageChannelEndpoints.Name), new() { ["addressId"] = "line-1", ["users"] = new[] { "maria" } });

        Assert.Equal("Nothing was saved: no user has the ID or user name 'nobody'.", unknown);
        Assert.Equal(ContactCenterSetupToolBase.NotAllowedMessage, notAllowed);
        _addresses.Verify(manager => manager.UpdateAsync(It.IsAny<OmnichannelChannelEndpoint>(), It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task AddressUsage_NamesTheEntryPointsQueuesAndLineAgentsThatUseAnAddress()
    {
        _harness.EntryPoints.Entries.Add(new ContactCenterEntryPoint { ItemId = "entry-1", Name = "Main line", AddressIds = ["line-1"] });
        _harness.AddQueue("support", "Support", queue => queue.InboundChannelEndpointId = "line-1");
        _line.Put(new OutboundLineSettings { UserIds = ["user-maria"] });

        var services = _harness.Build();
        var uses = await ActivatorUtilities.CreateInstance<ContactCenterAddressUsageProvider>(services).GetUsesAsync(_line, TestContext.Current.CancellationToken);

        Assert.Contains("the entry point 'Main line'", uses);
        Assert.Contains("the queue 'Support'", uses);
        Assert.Contains("1 agents who dial out from it", uses);
    }

    [Fact]
    public async Task DeleteCalendar_KeepsAScheduleAQueueFollowsThroughTheUsageProviders()
    {
        _harness.AddCalendar("calendar-1", "Support hours");
        _harness.AddQueue("support", "Support", queue => queue.BusinessHoursCalendarId = "calendar-1");

        var json = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new DeleteContactCenterRecordTool(), _harness.Build(), new()
        {
            ["kind"] = "businessHoursCalendar",
            ["id"] = "calendar-1",
        }));

        Assert.False(json.GetProperty("deleted").GetBoolean());
        Assert.Equal("Queue 'Support' follows it.", json.GetProperty("usedBy")[0].GetString());
        Assert.Single(_harness.Calendars.Entries);
    }

    [Fact]
    public async Task ScheduleUsage_NamesTheDialerProfilesThatUseAScheduleAsACallingCalendar()
    {
        _harness.DialerProfiles.Entries.Add(new DialerProfile { ItemId = "profile-1", Name = "Power", CallingCalendarId = "calendar-1" });
        var services = _harness.Build();

        var uses = await services.GetServices<IBusinessHoursScheduleUsageProvider>().GetUsagesAsync("calendar-1", TestContext.Current.CancellationToken);

        Assert.Equal(["Dialer profile 'Power' uses it as a calling calendar."], uses);
    }
}
