using CrestApps.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Managements.AI;
using CrestApps.OrchardCore.Omnichannel.Managements.Services;
using CrestApps.OrchardCore.Staff.Core.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Tests.Modules.Omnichannel.AITools;

/// <summary>
/// Scheduling, logging and changing activities through the AI tools, by the rules of the contact's Create and Log inbound
/// pages.
/// </summary>
public sealed class CrmActivityToolTests
{
    private readonly ManagementToolHarness _harness = new();
    private readonly List<ActivityDispositionRequest> _applied = [];

    public CrmActivityToolTests()
    {
        _harness.ContentItems["contact-1"] = Contact("contact-1", "Ana Diaz");
        _harness.FlowSettings
            .Setup(service => service.GetConfiguredSubjectTypesAsync(SubjectDirection.Outbound, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ContentTypeDefinition("SalesCall", "Sales call", [], [])]);
        _harness.FlowSettings
            .Setup(service => service.GetConfiguredSubjectTypesAsync(SubjectDirection.Inbound, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ContentTypeDefinition("SupportCall", "Support call", [], [])]);
        _harness.FlowSettings
            .Setup(service => service.FindConfiguredFlowSettingsAsync("SalesCall", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SubjectFlowSettings { SubjectContentType = "SalesCall", Channel = OmnichannelConstants.Channels.Phone, CampaignId = "campaign-1", ChannelEndpointId = "line-1" });
        _harness.FlowSettings
            .Setup(service => service.FindConfiguredFlowSettingsAsync("SupportCall", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SubjectFlowSettings { SubjectContentType = "SupportCall", Direction = SubjectDirection.Inbound, Channel = OmnichannelConstants.Channels.Phone, RequireDisposition = true });
        _harness.Dispositions.Items.Add(new OmnichannelDisposition { ItemId = "resolved", Name = "Resolved" });
        _harness.Dispositions.Items.Add(new OmnichannelDisposition { ItemId = "wrong-number", Name = "Wrong number" });
        _harness.SubjectActions.Add(new SubjectAction { ItemId = "action-1", SubjectContentType = "SupportCall", DispositionId = "resolved", Source = OmnichannelConstants.ActionTypes.NewActivity });

        var dispositions = new Mock<IActivityDispositionService>();
        dispositions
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
            users.Setup(manager => manager.FindByIdAsync(It.IsAny<string>())).ReturnsAsync((string id) => new User { UserId = id, UserName = "omar" });
            users.Setup(manager => manager.GetUserIdAsync(It.IsAny<IUser>())).ReturnsAsync((IUser user) => ((User)user).UserId);
            users.Setup(manager => manager.GetUserNameAsync(It.IsAny<IUser>())).ReturnsAsync((IUser user) => ((User)user).UserName);

            services.AddSingleton(users.Object);
            services.AddSingleton(typeof(IStringLocalizer<>), typeof(PassThroughStringLocalizer<>));
            services.AddSingleton(TestContactMethods.Accessor);
            services.AddSingleton(dispositions.Object);
            services.AddSingleton<ICatalog<OmnichannelDisposition>>(provider => provider.GetRequiredService<INamedCatalog<OmnichannelDisposition>>());
            var search = new Mock<IUserSearchService>();
            search.Setup(service => service.GetAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IEnumerable<string> ids, CancellationToken _) => ids.Select(id => new UserSearchResult { UserId = id, UserName = "omar", IsEnabled = true }).ToArray());
            services.AddSingleton(new PersonLookup(search.Object, users.Object));
            services.AddScoped<OmnichannelActivityCreationService>();
        };
    }

    [Fact]
    public async Task TheApprovalCard_NamesTheContactAndWhatChanges()
    {
        // Arrange
        AddActivity("open");
        var create = new ToolCallSentence<ActivityCallDescriber>(CreateOmnichannelActivityTool.TheName);
        var update = new ToolCallSentence<ActivityCallDescriber>(UpdateOmnichannelActivitiesTool.TheName);

        // Act
        var scheduled = await InvokeAsync(create, Schedule());
        var logged = await InvokeAsync(create, new() { ["contactId"] = "contact-1", ["mode"] = "logInbound", ["disposition"] = "Resolved" });
        var unknown = await InvokeAsync(create, new() { ["contactId"] = "nobody" });
        var changed = await InvokeAsync(update, new() { ["ids"] = new[] { "open", "missing" }, ["urgencyLevel"] = "High", ["notes"] = "Called back" });
        var none = await InvokeAsync(update, new() { ["ids"] = new[] { "missing" } });

        // Assert
        Assert.StartsWith("Schedule an activity for Ana Diaz on ", scheduled, StringComparison.Ordinal);
        Assert.EndsWith(", for you to do.", scheduled, StringComparison.Ordinal);
        Assert.Equal("Log a call or message that came in from Ana Diaz, with the outcome 'Resolved'. What the outcome sets off, such as a follow-up, happens too.", logged);
        Assert.Equal("This will be refused: the contact or lead was not found.", unknown);
        Assert.Equal("Change 1 activity of Ana Diaz: set the urgency to High, correct the outcome or the notes.", changed);
        Assert.Equal("This will be refused: none of the activities was found.", none);
    }

    [Fact]
    public async Task AFollowUp_IsScheduled_WithWhatItsSubjectIsSetUpWith()
    {
        // Act
        var result = AgentToolTestContext.ReadJson(await InvokeAsync(new CreateOmnichannelActivityTool(), Schedule()));

        // Assert
        var activity = Assert.Single(_harness.CreatedActivities);
        Assert.Equal(("contact-1", "SalesCall", "campaign-1", "line-1"), (activity.ContactContentItemId, activity.SubjectContentType, activity.CampaignId, activity.ChannelEndpointId));
        Assert.Equal(AgentToolTestContext.UserId, activity.AssignedToId);
        Assert.Equal((ActivityUrgencyLevel.High, ActivityStatus.NotStated, "Ask about the renewal"), (activity.UrgencyLevel, activity.Status, activity.Instructions));
        Assert.NotEqual(default, activity.ScheduledUtc);
        Assert.Equal("new-activity", result.GetProperty("created").GetProperty("id").GetString());
    }

    [Theory]
    [InlineData("subject", "Support call", "'Support call' is not an outbound subject. The subjects are: Sales call (SalesCall).")]
    [InlineData("scheduledAt", "next week", "scheduledAt")]
    [InlineData("disposition", "Resolved", "disposition doesn't go with the mode schedule.")]
    [InlineData("urgencyLevel", "Burning", "urgencyLevel must be one of")]
    [InlineData("mode", "draft", "mode must be schedule or logInbound.")]
    public async Task AFollowUpThatCannotBeScheduled_IsRefused_AndSaysWhy(string argument, string value, string expected)
    {
        // Arrange
        var arguments = Schedule();
        arguments[argument] = value;

        // Act
        var result = await InvokeAsync(new CreateOmnichannelActivityTool(), arguments);

        // Assert
        Assert.StartsWith("Nothing was created", result, StringComparison.Ordinal);
        Assert.Contains(expected, result, StringComparison.Ordinal);
        Assert.Empty(_harness.CreatedActivities);
    }

    [Fact]
    public async Task AConvertedLead_TakesNoNewActivities()
    {
        // Arrange
        _harness.ContentItems["contact-1"].Alter<LeadPart>(part => part.IsConverted = true);

        // Act
        var result = await InvokeAsync(new CreateOmnichannelActivityTool(), Schedule());

        // Assert
        Assert.Contains("This lead was converted, so new activities go on the contact it became.", result, StringComparison.Ordinal);
        Assert.Empty(_harness.CreatedActivities);
    }

    [Fact]
    public async Task ACallThatCameIn_IsLogged_AndRunsItsDisposition()
    {
        // Act
        var result = AgentToolTestContext.ReadJson(await InvokeAsync(new CreateOmnichannelActivityTool(), new() { ["contactId"] = "contact-1", ["mode"] = "logInbound", ["disposition"] = "resolved", ["notes"] = "Reset the password." }));

        // Assert
        var activity = Assert.Single(_harness.CreatedActivities);
        Assert.Equal(("SupportCall", ActivitySources.Inbound), (activity.SubjectContentType, activity.Source));
        var request = Assert.Single(_applied);
        Assert.Equal(("resolved", "Reset the password."), (request.DispositionId, request.Notes));
        Assert.Equal("Completed", result.GetProperty("logged").GetProperty("status").GetString());
    }

    [Theory]
    [InlineData("Wrong number", "It offers: Resolved.")]
    [InlineData(null, "isposition")]
    public async Task ACallThatCameIn_NeedsADispositionItsSubjectOffers(string disposition, string expected)
    {
        // Act
        var result = await InvokeAsync(new CreateOmnichannelActivityTool(), new() { ["contactId"] = "contact-1", ["mode"] = "logInbound", ["disposition"] = disposition });

        // Assert
        Assert.StartsWith("Nothing was created", result, StringComparison.Ordinal);
        Assert.Contains(expected, result, StringComparison.Ordinal);
        Assert.Empty(_harness.CreatedActivities);
        Assert.Empty(_applied);
    }

    [Fact]
    public async Task OnlyOpenActivities_AreRescheduled()
    {
        // Arrange
        AddActivity("open");
        AddActivity("done").Status = ActivityStatus.Completed;

        // Act
        var result = AgentToolTestContext.ReadJson(await InvokeAsync(new UpdateOmnichannelActivitiesTool(), new() { ["ids"] = new[] { "open", "done", "gone" }, ["scheduledAt"] = "2026-11-21T14:00" }));

        // Assert
        Assert.Equal("open", Assert.Single(_harness.UpdatedActivities).ItemId);
        Assert.Equal("open", Assert.Single(result.GetProperty("changed").EnumerateArray()).GetProperty("id").GetString());
        Assert.Equal(["done", "gone"], result.GetProperty("leftUnchanged").EnumerateArray().Select(entry => entry.GetProperty("id").GetString()).Order(StringComparer.Ordinal));
        Assert.StartsWith("1 activity was changed. 2 left as they are", result.GetProperty("message").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task OnlyACompletedActivity_GetsAnotherDisposition_AndNoActionRuns()
    {
        // Arrange
        AddActivity("open", "SupportCall");
        var done = AddActivity("done", "SupportCall");
        done.Status = ActivityStatus.Completed;
        done.DispositionId = "wrong-number";

        // Act
        var result = AgentToolTestContext.ReadJson(await InvokeAsync(new UpdateOmnichannelActivitiesTool(), new() { ["ids"] = new[] { "open", "done" }, ["disposition"] = "Resolved" }));

        // Assert
        Assert.Equal("resolved", done.DispositionId);
        Assert.Contains("completeOmnichannelActivity", Assert.Single(result.GetProperty("leftUnchanged").EnumerateArray()).GetProperty("reason").GetString(), StringComparison.Ordinal);
        Assert.Equal("done", Assert.Single(_harness.UpdatedActivities).ItemId);
        Assert.Empty(_applied);
    }

    [Theory]
    [InlineData(null, null, "say what to change")]
    [InlineData("2026-11-21T14:00", "Resolved", "Change them in two calls")]
    public async Task AChange_IsOfOpenOrOfCompletedActivities(string scheduledAt, string disposition, string expected)
    {
        // Arrange
        AddActivity("open");

        // Act
        var result = await InvokeAsync(new UpdateOmnichannelActivitiesTool(), new() { ["ids"] = new[] { "open" }, ["scheduledAt"] = scheduledAt, ["disposition"] = disposition });

        // Assert
        Assert.Contains(expected, result, StringComparison.Ordinal);
        Assert.Empty(_harness.UpdatedActivities);
    }

    private Task<string> InvokeAsync(Microsoft.Extensions.AI.AIFunction tool, Dictionary<string, object> arguments)
        => AgentToolTestContext.InvokeAsync(tool, _harness.Build(), arguments);

    private OmnichannelActivity AddActivity(string id, string subject = "SalesCall")
    {
        var activity = new OmnichannelActivity
        {
            ItemId = id,
            ContactContentItemId = "contact-1",
            SubjectContentType = subject,
            Status = ActivityStatus.NotStated,
            InteractionType = ActivityInteractionType.Manual,
            AssignedToId = AgentToolTestContext.UserId,
            ScheduledUtc = new DateTime(2026, 11, 20, 15, 0, 0, DateTimeKind.Utc),
        };

        _harness.Activities[id] = activity;

        return activity;
    }

    private static Dictionary<string, object> Schedule()
        => new()
        {
            ["contactId"] = "contact-1",
            ["scheduledAt"] = "2026-11-20T09:30",
            ["instructions"] = "Ask about the renewal",
            ["urgencyLevel"] = "High",
        };

    private static ContentItem Contact(string id, string displayText)
    {
        var contact = new ContentItem { ContentItemId = id, ContentType = "Contact", DisplayText = displayText, Published = true };
        contact.Weld(new OmnichannelContactPart());

        return contact;
    }
}
