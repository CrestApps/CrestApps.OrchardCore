using System.Text.Json;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Managements.AI;
using CrestApps.OrchardCore.Omnichannel.Managements.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Security.Permissions;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Tests.Modules.Omnichannel.AITools;

/// <summary>
/// The CRM activity tools of issue #1412's part C6: <c>createOmnichannelActivity</c> schedules or logs an activity with
/// the rules of the contact's Create and Log Inbound pages, <c>updateOmnichannelActivities</c> runs a Manage Activities
/// bulk action through the service the page now uses, or corrects a completed activity's disposition, and
/// <c>deleteOmnichannelAddress</c> keeps an address something still uses.
/// </summary>
public sealed class CrmActivityToolTests
{
    private readonly ManagementToolHarness _harness = new();
    private readonly Mock<IActivityDispositionService> _dispositions = new();
    private readonly List<ActivityDispositionRequest> _applied = [];
    private readonly List<string> _addressUses = [];
    private readonly List<OmnichannelChannelEndpoint> _deletedAddresses = [];

    public CrmActivityToolTests()
    {
        _harness.ContentItems["contact-1"] = Contact("contact-1", "Ana Diaz");
        _harness.FlowSettings
            .Setup(service => service.GetConfiguredSubjectTypesAsync(SubjectDirection.Outbound, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ContentTypeDefinition("SalesCall", "Sales Call", [], [])]);
        _harness.FlowSettings
            .Setup(service => service.GetConfiguredSubjectTypesAsync(SubjectDirection.Inbound, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ContentTypeDefinition("SupportCall", "Support Call", [], [])]);
        _harness.FlowSettings
            .Setup(service => service.FindConfiguredFlowSettingsAsync("SalesCall", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SubjectFlowSettings { SubjectContentType = "SalesCall", Channel = OmnichannelConstants.Channels.Phone, CampaignId = "campaign-1", ChannelEndpointId = "line-1" });
        _harness.FlowSettings
            .Setup(service => service.FindConfiguredFlowSettingsAsync("SupportCall", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SubjectFlowSettings { SubjectContentType = "SupportCall", Direction = SubjectDirection.Inbound, Channel = OmnichannelConstants.Channels.Phone, RequireDisposition = true });
        _harness.Dispositions.Items.Add(new OmnichannelDisposition { ItemId = "resolved", Name = "Resolved" });
        _harness.Dispositions.Items.Add(new OmnichannelDisposition { ItemId = "wrong-number", Name = "Wrong number" });
        _harness.SubjectActions.Add(new SubjectAction { ItemId = "action-1", SubjectContentType = "SupportCall", DispositionId = "resolved", Source = OmnichannelConstants.ActionTypes.NewActivity });
        _harness.SubjectActions.Add(new SubjectAction { ItemId = "action-2", SubjectContentType = "SalesCall", DispositionId = "resolved", Source = OmnichannelConstants.ActionTypes.Finish });

        _dispositions
            .Setup(service => service.ApplyAsync(It.IsAny<ActivityDispositionRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ActivityDispositionRequest request, CancellationToken _) =>
            {
                _applied.Add(request);
                request.Activity.Status = ActivityStatus.Completed;

                return ActivityDispositionResult.Success(request.Activity);
            });

        _harness.Configure = services =>
        {
            var users = new Mock<UserManager<IUser>>(new Mock<IUserStore<IUser>>().Object, null, null, null, null, null, null, null, null);
            var omar = new User { UserId = "user-omar", UserName = "omar" };
            users.Setup(manager => manager.FindByIdAsync(It.IsAny<string>())).ReturnsAsync((string id) => id == omar.UserId ? omar : null);
            users.Setup(manager => manager.FindByNameAsync("omar")).ReturnsAsync(omar);
            users.Setup(manager => manager.GetUserIdAsync(It.IsAny<IUser>())).ReturnsAsync((IUser user) => ((User)user).UserId);
            users.Setup(manager => manager.GetUserNameAsync(It.IsAny<IUser>())).ReturnsAsync((IUser user) => ((User)user).UserName);

            services.AddSingleton(users.Object);
            services.AddSingleton(typeof(IStringLocalizer<>), typeof(PassThroughStringLocalizer<>));
            services.AddSingleton(TestContactMethods.Accessor);
            services.AddSingleton(_dispositions.Object);
            services.AddSingleton<ICatalog<OmnichannelDisposition>>(provider => provider.GetRequiredService<INamedCatalog<OmnichannelDisposition>>());
            services.AddSingleton<ICatalogManager<OmnichannelCampaign>>(_harness.Campaigns);
            services.AddSingleton(Options.Create(new ActivitySourceOptions()));
            services.AddSingleton(new Mock<global::YesSql.ISession>().Object);
            services.AddScoped<OmnichannelActivityCreationService>();
            services.AddScoped<ActivityBulkChangeService>();

            var addresses = new Mock<IOmnichannelAddressUsageProvider>();
            addresses.Setup(provider => provider.GetUsesAsync(It.IsAny<OmnichannelChannelEndpoint>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => _addressUses.ToList());
            services.AddSingleton(addresses.Object);
        };
    }

    [Fact]
    public async Task CreateOmnichannelActivity_RefusesACallerWhoIsNotSignedInOrMayNotEditActivities()
    {
        var notSignedIn = await AgentToolTestContext.InvokeAsync(new CreateOmnichannelActivityTool(), _harness.Build(signedIn: false), Schedule());
        var notAllowed = await AgentToolTestContext.InvokeAsync(new CreateOmnichannelActivityTool(), _harness.Build(authorize: (permission, _) => permission.Name != OmnichannelConstants.Permissions.EditActivity.Name), Schedule());

        Assert.Equal(AIToolCallerAuthorization.NotAllowedMessage, notSignedIn);
        Assert.Equal(AIToolCallerAuthorization.NotAllowedMessage, notAllowed);
        Assert.Empty(_harness.CreatedActivities);
    }

    [Fact]
    public async Task CreateOmnichannelActivity_SchedulesAnOutboundActivityWithTheSubjectFlowsDelivery()
    {
        var result = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new CreateOmnichannelActivityTool(), _harness.Build(), Schedule()));

        var activity = Assert.Single(_harness.CreatedActivities);
        Assert.Equal("contact-1", activity.ContactContentItemId);
        Assert.Equal("SalesCall", activity.SubjectContentType);
        Assert.Equal("campaign-1", activity.CampaignId);
        Assert.Equal("line-1", activity.ChannelEndpointId);
        Assert.Equal(OmnichannelConstants.Channels.Phone, activity.Channel);
        Assert.Equal("user-omar", activity.AssignedToId);
        Assert.Equal(ActivityUrgencyLevel.High, activity.UrgencyLevel);
        Assert.Equal("Ask about the renewal", activity.Instructions);
        Assert.Equal(ActivityStatus.NotStated, activity.Status);
        Assert.NotEqual(default, activity.ScheduledUtc);
        Assert.Equal("new-activity", result.GetProperty("created").GetProperty("id").GetString());
    }

    [Fact]
    public async Task CreateOmnichannelActivity_RefusesASubjectThatIsNotOutbound()
    {
        var arguments = Schedule();
        arguments["subjectContentType"] = "SupportCall";

        var result = await AgentToolTestContext.InvokeAsync(new CreateOmnichannelActivityTool(), _harness.Build(), arguments);

        Assert.StartsWith("Nothing was created: The subject must be one of the outbound subjects", result);
        Assert.Empty(_harness.CreatedActivities);
    }

    [Fact]
    public async Task CreateOmnichannelActivity_RefusesAConvertedLead()
    {
        var lead = Contact("lead-1", "Old lead");
        lead.Alter<LeadPart>(part => part.IsConverted = true);
        _harness.ContentItems["lead-1"] = lead;
        var arguments = Schedule();
        arguments["contactContentItemId"] = "lead-1";

        var result = await AgentToolTestContext.InvokeAsync(new CreateOmnichannelActivityTool(), _harness.Build(), arguments);

        Assert.Equal("Nothing was created: This lead was converted, so new activities go on the contact it became.", result);
        Assert.Empty(_harness.CreatedActivities);
    }

    [Fact]
    public async Task CreateOmnichannelActivity_LogsAnInboundActivityAndRunsItsDisposition()
    {
        var result = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new CreateOmnichannelActivityTool(), _harness.Build(), new Dictionary<string, object>
        {
            ["contactContentItemId"] = "contact-1",
            ["mode"] = "logInbound",
            ["dispositionId"] = "resolved",
            ["notes"] = "Reset the password.",
            ["followUps"] = new[] { new Dictionary<string, object> { ["actionId"] = "action-1", ["preparationNotes"] = "Check it worked", ["addToCalendar"] = true } },
        }));

        var activity = Assert.Single(_harness.CreatedActivities);
        Assert.Equal("SupportCall", activity.SubjectContentType);
        Assert.Equal(ActivitySources.Inbound, activity.Source);
        var request = Assert.Single(_applied);
        Assert.Equal("resolved", request.DispositionId);
        Assert.Equal("Reset the password.", request.Notes);
        Assert.Equal("Check it worked", request.ActionPreparationNotes["action-1"]);
        Assert.Contains("action-1", request.ActionsToCalendar);
        Assert.Equal("Completed", result.GetProperty("logged").GetProperty("status").GetString());
    }

    [Fact]
    public async Task CreateOmnichannelActivity_RefusesADispositionTheInboundSubjectDoesNotOffer()
    {
        var result = await AgentToolTestContext.InvokeAsync(new CreateOmnichannelActivityTool(), _harness.Build(), new Dictionary<string, object>
        {
            ["contactContentItemId"] = "contact-1",
            ["mode"] = "logInbound",
            ["dispositionId"] = "wrong-number",
        });

        Assert.Equal("Nothing was created: The selected Disposition is invalid.", result);
        Assert.Empty(_harness.CreatedActivities);
        Assert.Empty(_applied);
    }

    [Fact]
    public async Task UpdateOmnichannelActivities_RefusesACallerWithoutManageActivities()
    {
        AddActivity("activity-1");

        var result = await AgentToolTestContext.InvokeAsync(new UpdateOmnichannelActivitiesTool(), _harness.Build(authorize: (permission, _) => permission.Name != OmnichannelConstants.Permissions.ManageActivities.Name), Reschedule("activity-1"));

        Assert.Equal(AIToolCallerAuthorization.NotAllowedMessage, result);
        Assert.Empty(_harness.UpdatedActivities);
    }

    [Fact]
    public async Task UpdateOmnichannelActivities_ReschedulesTheActivitiesABulkActionMayChange()
    {
        AddActivity("activity-1");
        AddActivity("activity-2").Status = ActivityStatus.Completed;

        var result = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new UpdateOmnichannelActivitiesTool(), _harness.Build(), Reschedule("activity-1", "activity-2")));

        Assert.Equal(1, result.GetProperty("processed").GetInt32());
        Assert.Equal("activity-2", Assert.Single(result.GetProperty("notChangeable").EnumerateArray()).GetString());
        var updated = Assert.Single(_harness.UpdatedActivities);
        Assert.Equal("activity-1", updated.ItemId);
        Assert.NotEqual(default, updated.ScheduledUtc);
    }

    [Fact]
    public async Task UpdateOmnichannelActivities_RefusesPurgingAndAnUnknownAction()
    {
        AddActivity("activity-1");

        var result = await AgentToolTestContext.InvokeAsync(new UpdateOmnichannelActivitiesTool(), _harness.Build(), new Dictionary<string, object>
        {
            ["ids"] = new[] { "activity-1" },
            ["action"] = "purge",
        });

        Assert.StartsWith("Nothing was changed: action must be one of", result);
        Assert.Contains("purgeOmnichannelActivities", result);
        Assert.Empty(_harness.UpdatedActivities);
    }

    [Fact]
    public async Task UpdateOmnichannelActivities_CorrectsACompletedActivitysDispositionWithoutRunningItsActions()
    {
        var activity = AddActivity("activity-1", "SupportCall");
        activity.Status = ActivityStatus.Completed;
        activity.DispositionId = "wrong-number";

        var result = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new UpdateOmnichannelActivitiesTool(), _harness.Build(), new Dictionary<string, object>
        {
            ["ids"] = new[] { "activity-1" },
            ["action"] = "correctDisposition",
            ["dispositionId"] = "resolved",
        }));

        Assert.Equal(1, result.GetProperty("processed").GetInt32());
        Assert.Equal("resolved", activity.DispositionId);
        Assert.Single(_harness.UpdatedActivities);
        Assert.Empty(_applied);
    }

    [Fact]
    public async Task UpdateOmnichannelActivities_RefusesToCorrectAnActivityThatIsNotCompleted()
    {
        AddActivity("activity-1", "SupportCall");

        var result = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new UpdateOmnichannelActivitiesTool(), _harness.Build(), new Dictionary<string, object>
        {
            ["ids"] = new[] { "activity-1" },
            ["action"] = "correctDisposition",
            ["dispositionId"] = "resolved",
        }));

        Assert.Equal(0, result.GetProperty("processed").GetInt32());
        Assert.Contains("Only a completed activity", result.GetProperty("refused")[0].GetProperty("reason").GetString());
        Assert.Empty(_harness.UpdatedActivities);
    }

    [Fact]
    public async Task DeleteOmnichannelAddress_RefusesAnAddressSomethingStillUses()
    {
        AddAddress();
        _addressUses.Add("the entry point 'Main line'");

        var result = await AgentToolTestContext.InvokeAsync(new DeleteOmnichannelAddressTool(), _harness.Build(), new Dictionary<string, object> { ["id"] = "line-1" });

        Assert.StartsWith("Nothing was deleted: the address 'Main line' (+17025550100) is still used by the entry point 'Main line'.", result);
        Assert.NotNull(await _harness.Endpoints.FindByIdAsync("line-1", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task DeleteOmnichannelAddress_DeletesAnAddressNothingUses()
    {
        AddAddress();

        var result = AgentToolTestContext.ReadJson(await AgentToolTestContext.InvokeAsync(new DeleteOmnichannelAddressTool(), _harness.Build(), new Dictionary<string, object> { ["id"] = "line-1" }));

        Assert.Equal("line-1", result.GetProperty("deleted").GetProperty("id").GetString());
        Assert.Null(await _harness.Endpoints.FindByIdAsync("line-1", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task DeleteOmnichannelAddress_RefusesACallerWithoutManageChannelEndpoints()
    {
        AddAddress();

        var result = await AgentToolTestContext.InvokeAsync(new DeleteOmnichannelAddressTool(), _harness.Build(authorize: (_, _) => false), new Dictionary<string, object> { ["id"] = "line-1" });

        Assert.Equal(AIToolCallerAuthorization.NotAllowedMessage, result);
        Assert.NotNull(await _harness.Endpoints.FindByIdAsync("line-1", TestContext.Current.CancellationToken));
    }

    private void AddAddress()
        => _harness.Endpoints.Items.Add(new OmnichannelChannelEndpoint { ItemId = "line-1", DisplayText = "Main line", Value = "+17025550100" });

    private OmnichannelActivity AddActivity(string id, string subject = "SalesCall")
    {
        var activity = new OmnichannelActivity
        {
            ItemId = id,
            ContactContentItemId = "contact-1",
            SubjectContentType = subject,
            Status = ActivityStatus.NotStated,
            InteractionType = ActivityInteractionType.Manual,
        };

        _harness.Activities[id] = activity;

        return activity;
    }

    private static Dictionary<string, object> Schedule()
        => new()
        {
            ["contactContentItemId"] = "contact-1",
            ["assignedTo"] = "omar",
            ["scheduledAt"] = "2026-11-20T09:30",
            ["instructions"] = "Ask about the renewal",
            ["urgencyLevel"] = "High",
        };

    private static Dictionary<string, object> Reschedule(params string[] ids)
        => new()
        {
            ["ids"] = ids,
            ["action"] = "reschedule",
            ["scheduledAt"] = "2026-11-21T10:00",
        };

    private static ContentItem Contact(string id, string name)
    {
        var item = new ContentItem { ContentItemId = id, ContentType = "Contact", DisplayText = name, Published = true, Latest = true };
        item.Alter<OmnichannelContactPart>(_ => { });

        return item;
    }
}
