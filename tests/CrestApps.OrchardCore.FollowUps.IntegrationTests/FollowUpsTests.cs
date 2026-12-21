using System.Net;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.Services;
using CrestApps.OrchardCore.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.FollowUps.IntegrationTests;

/// <summary>
/// Follow-ups on a real site: a due step is sent once however often its queue item comes back, a pause that lands while
/// a step is on its way neither loses the step's record nor sends it again, a workflow follows a step, the settings are
/// imported, and the admin pages open and act.
/// </summary>
[Collection(FollowUpsSiteCollection.Name)]
public sealed class FollowUpsTests
{
    private readonly FollowUpsSiteFixture _site;

    public FollowUpsTests(FollowUpsSiteFixture site)
    {
        _site = site;
    }

    [Fact]
    public async Task ADueStep_IsSentOnce_WhenItsQueueItemIsDeliveredAgain()
    {
        // Arrange
        var followUpId = await _site.ScheduleAsync("redelivered");

        // Act
        await _site.RunQueueAsync();
        await _site.RedeliverAsync(followUpId);
        await _site.RunQueueAsync();

        // Assert
        var followUp = await _site.LoadAsync(followUpId);
        Assert.Equal(1, TestFollowUpHandler.SentAbout("redelivered"));
        Assert.Equal([FollowUpStepStatus.Sent, FollowUpStepStatus.Scheduled], followUp.Steps.Select(step => step.Status));
        Assert.Equal(FollowUpState.Active, followUp.State);
    }

    [Fact]
    public async Task AStepSentWhileItsFollowUpIsPausedOnTheSite_IsRecorded_AndNotSentAgain()
    {
        // Arrange: while the step is being sent, an administrator chooses Pause.
        var followUpId = await _site.ScheduleAsync("paused");
        using var client = await _site.CreateClientAsync();
        TestFollowUpHandler.WhileSending("paused", _ => PostAsync(client, followUpId, "pause"));

        // Act
        await _site.RunQueueAsync();

        // Assert
        var followUp = await _site.LoadAsync(followUpId);
        Assert.Equal(FollowUpState.Paused, followUp.State);
        Assert.Equal("Paused by admin.", followUp.StateReason);
        Assert.Equal([FollowUpStepStatus.Sent, FollowUpStepStatus.Scheduled], followUp.Steps.Select(step => step.Status));

        // Act: resumed, and delivered again at once.
        await PostAsync(client, followUpId, "resume");
        await _site.RedeliverAsync(followUpId);
        await _site.RunQueueAsync();

        // Assert
        followUp = await _site.LoadAsync(followUpId);
        Assert.Equal(FollowUpState.Active, followUp.State);
        Assert.Equal(1, TestFollowUpHandler.SentAbout("paused"));
    }

    [Fact]
    public async Task AWorkflowThatStartsWithADueStep_CanCancelTheFollowUp()
    {
        // Arrange: a workflow cancels the follow-ups of the record "by-workflow" after their first step.
        await _site.RunRecipeAsync(new JsonObject
        {
            ["name"] = "FollowUpWorkflow",
            ["steps"] = new JsonArray(new JsonObject
            {
                ["name"] = "WorkflowType",
                ["data"] = new JsonArray(new JsonObject
                {
                    ["WorkflowTypeId"] = "4kx0testfollowupworkflow00",
                    ["Name"] = "Stop after the first step",
                    ["IsEnabled"] = true,
                    ["IsSingleton"] = false,
                    ["DeleteFinishedWorkflows"] = false,
                    ["Activities"] = new JsonArray(
                        new JsonObject
                        {
                            ["ActivityId"] = "4kx0testfollowupevent00000",
                            ["Name"] = "FollowUpDueEvent",
                            ["X"] = 10,
                            ["Y"] = 10,
                            ["IsStart"] = true,
                            ["Properties"] = new JsonObject { ["FollowUpKind"] = TestFollowUpHandler.Kind },
                        },
                        new JsonObject
                        {
                            ["ActivityId"] = "4kx0testfollowupcancel0000",
                            ["Name"] = "CancelFollowUpTask",
                            ["X"] = 300,
                            ["Y"] = 10,
                            ["IsStart"] = false,
                            ["Properties"] = new JsonObject
                            {
                                ["FollowUpKind"] = "{{ Workflow.Input.Kind }}",
                                ["SubjectKind"] = "{{ Workflow.Input.SubjectKind }}",
                                ["SubjectId"] = "{% if Workflow.Input.SubjectId == 'by-workflow' %}by-workflow{% endif %}",
                                ["Reason"] = "Step {{ Workflow.Input.Step }} of {{ Workflow.Input.StepCount }} was enough.",
                            },
                        }),
                    ["Transitions"] = new JsonArray(new JsonObject
                    {
                        ["SourceActivityId"] = "4kx0testfollowupevent00000",
                        ["SourceOutcomeName"] = "Done",
                        ["DestinationActivityId"] = "4kx0testfollowupcancel0000",
                    }),
                }),
            }),
        });

        var followUpId = await _site.ScheduleAsync("by-workflow");

        // Act
        await _site.RunQueueAsync();

        // Assert
        var followUp = await _site.LoadAsync(followUpId);
        Assert.Equal(1, TestFollowUpHandler.SentAbout("by-workflow"));
        Assert.Equal(FollowUpState.Canceled, followUp.State);
        Assert.Equal("Step 1 of 2 was enough.", followUp.StateReason);
        Assert.Equal([FollowUpStepStatus.Sent, FollowUpStepStatus.Canceled], followUp.Steps.Select(step => step.Status));
    }

    [Fact]
    public async Task TheSettingsRecipeStep_SetsAKindsSchedule()
    {
        // Act
        await _site.RunRecipeAsync(new JsonObject
        {
            ["name"] = "FollowUpSettings",
            ["steps"] = new JsonArray(new JsonObject
            {
                ["name"] = "Settings",
                ["FollowUpSettings"] = new JsonObject
                {
                    ["Kinds"] = new JsonObject
                    {
                        // A kind that isn't registered is kept for when its feature is turned on.
                        ["LaterFollowUp"] = new JsonObject { ["Enabled"] = false },
                        [TestFollowUpHandler.Kind] = new JsonObject
                        {
                            ["Enabled"] = true,
                            ["Offsets"] = new JsonArray("1.00:00:00", "300.00:00:00"),
                            ["SendWindow"] = new JsonObject { ["HoursScheduleId"] = "weekdays" },
                        },
                    },
                },
            }),
        });

        // Assert
        var settings = await _site.InTenantAsync(services => services.GetRequiredService<IFollowUpKindCatalog>().GetSettingsAsync(TestFollowUpHandler.Kind));
        Assert.True(settings.Enabled);
        Assert.Equal([TimeSpan.FromDays(1), TimeSpan.FromDays(300)], settings.Offsets);
        Assert.Equal("weekdays", settings.SendWindow.HoursScheduleId);
    }

    [Fact]
    public async Task TheAdminPages_Open_ForAnAdministrator_AndNotForOthers()
    {
        // Arrange
        var followUpId = await _site.ScheduleAsync("pages");
        await _site.CreateUserAsync("visitor");
        using var admin = await _site.CreateClientAsync();
        using var visitor = await _site.CreateClientAsync("visitor");

        foreach (var path in new[] { "Admin/follow-ups", $"Admin/follow-ups/{followUpId}", "Admin/Settings/followUps" })
        {
            // Act
            using var allowed = await admin.GetAsync(path, TestContext.Current.CancellationToken);
            using var refused = await visitor.GetAsync(path, TestContext.Current.CancellationToken);

            // Assert
            Assert.True(allowed.StatusCode == HttpStatusCode.OK, $"{path} answered {(int)allowed.StatusCode}.");
            Assert.Contains("Integration follow-up", await allowed.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
            Assert.True(refused.StatusCode != HttpStatusCode.OK, $"{path} opened for a visitor.");
        }
    }

    private static async Task PostAsync(HttpClient client, string followUpId, string action)
    {
        var page = await client.GetStringAsync($"Admin/follow-ups/{followUpId}", TestContext.Current.CancellationToken);
        using var response = await client.PostAsync($"Admin/follow-ups/{followUpId}/{action}", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = OrchardTestHost.AntiforgeryToken(page),
        }), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }
}
